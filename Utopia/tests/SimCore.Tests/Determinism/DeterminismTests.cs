using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using SimCore.Components;
using SimCore.Domain.ItemCore;
using SimCore.Infra;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Determinism
{
    /// <summary>
    /// 确定性回归夹具(技术设计 08 §8.3):固定种子 + 命令脚本 + N tick →
    /// 规范化 SHA256 摘要。基线漂移 = 构建失败,必须显式更新基线并说明原因。
    /// </summary>
    public class DeterminismTests
    {
        private const ulong Seed = 20261023;
        private const string ScriptName = "m0_combat.txt";

        [Fact]
        public void Script_ReproducesBaselineHash()
        {
            string actual1 = RunScript(Seed);
            string actual2 = RunScript(Seed);
            Assert.Equal(actual1, actual2); // 同进程两次运行逐位一致

            string actualPath = Path.Combine(OutputDir(), "Determinism", "scripts", "baseline.actual");
            File.WriteAllText(actualPath, actual1 + Environment.NewLine);

            string baselinePath = Path.Combine(OutputDir(), "Determinism", "scripts", "baseline.sha256");
            if (!File.Exists(baselinePath))
            {
                Assert.Fail($"基线文件缺失。实际哈希 = {actual1}(已写入 {actualPath})");
            }
            string expected = File.ReadAllText(baselinePath).Trim();
            Assert.Equal(expected, actual1);
        }

        [Fact]
        public void DifferentSeed_DifferentHash()
        {
            string a = RunScript(Seed);
            string b = RunScript(Seed + 1);
            Assert.NotEqual(a, b);
        }

        private static string OutputDir() => AppContext.BaseDirectory;

        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private sealed class CommandLine
        {
            public int Tick;
            public SimCommand Command;
        }

        /// <summary>确定性夹具跑脚本时累计的事件计数(订阅闭包与摘要共用)。</summary>
        private sealed class ScriptStats
        {
            public int Hit;
            public int Kill;
            public int Transfer;
            public int Gathered;
            public int LevelUp;
        }

        private static string RunScript(ulong seed)
        {
            SimEngine engine = CreateEngine(seed);
            (List<CommandLine> commands, int runTicks) = ParseScript(
                Path.Combine(OutputDir(), "Determinism", "scripts", ScriptName));
            return ExecuteScript(engine, commands, runTicks);
        }

        /// <summary>开档并发放表现层同款初始物资(纳入物品/生存系统确定性)。</summary>
        private static SimEngine CreateEngine(ulong seed)
        {
            var engine = SimEngine.Create(DataDir(), seed, Path.Combine(Path.GetTempPath(), "utopia-det-" + seed));
            // 确定性夹具固定困难档:基线只验证模拟逐位一致,默认难度由 DifficultyContentTests 覆盖。
            engine.StartNewGame(new Cell(0, 0), new Cell(8, 0), 0, 0, 0,
                engine.Content.DifficultyIdOf("difficulty:hard"));

            ushort berry = engine.Content.ItemIdOf("item:berry");
            ushort pickaxe = engine.Content.ItemIdOf("item:stone_pickaxe");
            engine.GrantItem(engine.Player, berry, 3);
            engine.GrantItem(engine.Player, pickaxe, 1);
            return engine;
        }

        /// <summary>按 tick 顺序投递脚本命令并逐 tick 追加状态摘要,返回最终哈希。</summary>
        private static string ExecuteScript(SimEngine engine, List<CommandLine> commands, int runTicks)
        {
            var stats = new ScriptStats();
            engine.Bus.Subscribe(EventIds.Hit, (in SimEvent ev) => stats.Hit++);
            engine.Bus.Subscribe(EventIds.Kill, (in SimEvent ev) => stats.Kill++);
            engine.Bus.Subscribe(EventIds.ItemTransferred, (in SimEvent ev) => stats.Transfer++);
            engine.Bus.Subscribe(EventIds.Gathered, (in SimEvent ev) => stats.Gathered++);
            engine.Bus.Subscribe(EventIds.LevelUp, (in SimEvent ev) => stats.LevelUp++);

            using IncrementalHash sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            Span<byte> i4 = stackalloc byte[4];
            Span<ItemStackView> stacks = stackalloc ItemStackView[ItemCore.MaxSlots];

            int next = 0;
            for (int tick = 0; tick < runTicks; tick++)
            {
                while (next < commands.Count && commands[next].Tick == tick)
                {
                    engine.EnqueueCommand(Resolve(commands[next].Command, engine));
                    next++;
                }
                engine.Tick();
                AppendTickState(sha, engine, stats, i4, stacks);
            }
            return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
        }

        /// <summary>把一个 tick 后的快照、事件计数、背包与跨 tick 状态按固定顺序追加进摘要。</summary>
        private static void AppendTickState(
            IncrementalHash sha, SimEngine engine, ScriptStats stats, Span<byte> i4, Span<ItemStackView> stacks)
        {
            AppendInt(sha, engine.Snapshot.Count, i4);
            AppendInt(sha, (int)(engine.TickCount & 0x7FFFFFFF), i4);
            AppendInt(sha, engine.World.AliveCount, i4);
            AppendInt(sha, stats.Hit, i4);
            AppendInt(sha, stats.Kill, i4);
            AppendInt(sha, stats.Transfer, i4);
            AppendInt(sha, stats.Gathered, i4);
            AppendInt(sha, stats.LevelUp, i4);

            SimSnapshot snap = engine.Snapshot;
            for (int e = 0; e < snap.Count; e++)
            {
                AppendInt(sha, snap.Ids[e], i4);
                AppendInt(sha, snap.Pos[e * 2], i4);
                AppendInt(sha, snap.Pos[e * 2 + 1], i4);
                AppendInt(sha, snap.HpMp[e * 2], i4);
                AppendInt(sha, snap.HpMp[e * 2 + 1], i4);
                AppendInt(sha, snap.StatHash[e], i4);
                AppendInt(sha, snap.Flags[e], i4);
            }

            // 玩家背包(按 slot 升序)与技能冷却(跨 tick 状态)。
            int n = engine.Items.CopyInventory(engine.Player, stacks);
            AppendInt(sha, n, i4);
            for (int i = 0; i < n; i++)
            {
                AppendInt(sha, stacks[i].ItemId, i4);
                AppendInt(sha, stacks[i].Count, i4);
            }
            if (engine.World.Has<CompSkills>(engine.Player))
            {
                ref CompSkills skills = ref engine.World.Get<CompSkills>(engine.Player);
                AppendInt(sha, skills.Count, i4);
                for (int i = 0; i < skills.Count; i++)
                {
                    AppendInt(sha, skills.Slots[i].SkillRef, i4);
                    AppendInt(sha, (int)(skills.Slots[i].ReadyTick & 0x7FFFFFFF), i4);
                }
            }
            if (engine.World.Has<CompNeeds>(engine.Player))
            {
                ref CompNeeds needs = ref engine.World.Get<CompNeeds>(engine.Player);
                AppendInt(sha, needs.Hunger.Raw, i4);
                AppendInt(sha, needs.Thirst.Raw, i4);
                AppendInt(sha, needs.BodyTemp.Raw, i4);
            }
        }

        private const int PlayerToken = int.MinValue + 1;
        private const int MonsterToken = int.MinValue + 2;

        /// <summary>把脚本里的 actor/a 语义标记(player/monster)解析为运行期 EntityId。</summary>
        private static SimCommand Resolve(in SimCommand cmd, SimEngine engine)
        {
            uint actor = cmd.Actor.Value;
            EntityId resolvedActor = actor == 0xFFFFFFFEu ? engine.Player
                : actor == 0xFFFFFFFDu ? engine.Monster
                : cmd.Actor;

            int a = cmd.A;
            if (a == PlayerToken) a = (int)engine.Player.Value;
            else if (a == MonsterToken) a = (int)engine.Monster.Value;

            return new SimCommand(cmd.Type, resolvedActor, a, cmd.B, cmd.Payload);
        }

        private static void AppendInt(IncrementalHash sha, int value, Span<byte> buffer)
        {
            BinaryPrimitives.WriteInt32LittleEndian(buffer, value);
            sha.AppendData(buffer);
        }

        private static (List<CommandLine>, int) ParseScript(string path)
        {
            var commands = new List<CommandLine>();
            int run = 0;
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                if (line.StartsWith("run ", StringComparison.Ordinal))
                {
                    run = int.Parse(line.Substring(4).Trim());
                    continue;
                }
                int colon = line.IndexOf(':');
                if (colon < 0) throw new InvalidDataException("脚本行缺少 ':' : " + line);
                string left = line.Substring(0, colon).Trim();
                if (!left.StartsWith("tick ", StringComparison.Ordinal)) throw new InvalidDataException("未知脚本行: " + line);
                int tick = int.Parse(left.Substring(5).Trim());
                string right = line.Substring(colon + 1).Trim();
                commands.Add(new CommandLine { Tick = tick, Command = ParseCommand(right) });
            }
            if (run <= 0) throw new InvalidDataException("脚本缺少 run N");
            return (commands, run);
        }

        private static SimCommand ParseCommand(string text)
        {
            string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            ushort cmd = 0;
            int a = 0, b = 0;
            string actor = "player";
            for (int i = 0; i < parts.Length - 1; i++)
            {
                switch (parts[i])
                {
                    case "cmd": cmd = CommandIdOf(parts[++i]); break;
                    case "actor": actor = parts[++i]; break;
                    case "a":
                    {
                        string val = parts[++i];
                        a = val == "player" ? PlayerToken : val == "monster" ? MonsterToken : int.Parse(val);
                        break;
                    }
                    case "b": b = int.Parse(parts[++i]); break;
                }
            }
            // actor 在运行期解析(player/monster 的实体 ID 由开档决定)。
            var actorToken = new EntityId(actor == "player" ? 0xFFFFFFFEu : actor == "monster" ? 0xFFFFFFFDu : uint.Parse(actor));
            // 脚本/AI 的采集命令使用“自动选最优工具”哨兵(玩家 UI 才传具体选中工具)。
            uint payload = cmd == CommandIds.Gather ? GatherPayload.AutoTool : 0u;
            return new SimCommand(cmd, actorToken, a, b, payload);
        }

        private static ushort CommandIdOf(string token)
        {
            return token switch
            {
                "MoveTo" => CommandIds.MoveTo,
                "StopMove" => CommandIds.StopMove,
                "CastSkill" => CommandIds.CastSkill,
                "BasicAttack" => CommandIds.BasicAttack,
                "PlaceBlock" => CommandIds.PlaceBlock,
                "RemoveBlock" => CommandIds.RemoveBlock,
                "UseItem" => CommandIds.UseItem,
                "Gather" => CommandIds.Gather,
                "EatDrink" => CommandIds.EatDrink,
                _ => ushort.Parse(token),
            };
        }
    }
}
