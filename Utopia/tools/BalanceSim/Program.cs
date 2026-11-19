using System;
using System.Collections.Generic;
using System.Diagnostics;
using SimCore.Components;
using SimCore.Domain.EntityCore;
using SimCore.Domain.ItemCore;
using SimCore.Infra;
using SimCore.World;
using DomainWorld = SimCore.Domain.WorldCore;

namespace BalanceSim
{
    /// <summary>
    /// 无头数值平衡推演(M4/M5):固定种子批量战斗,输出胜率/平均 tick。
    /// 只依赖 SimCore,不启动 Godot;场景参数走 CLI,内容/敌人数据仍由 data/ 提供。
    ///
    /// 用法:
    ///   dotnet run --project tools/BalanceSim -- --data data --trials 20 \
    ///       --monsters 1 --max-ticks 3000 --weapon item:iron_sword
    ///   dotnet run --project tools/BalanceSim -- --data data --trials 20 \
    ///       --boss --level 8 --weapon item:iron_sword --armor item:iron_armor
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            string dataDir = "data";
            int trials = 20;
            int monsters = 1;
            int maxTicks = 3000;
            ulong seed = 20261030;
            string weaponId = "";
            string armorId = "";
            string trinketId = "";
            bool probe = false;
            int probeRadius = 512;
            bool boss = false;
            int level = 0;

            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--data": dataDir = Next(args, ref i, dataDir); break;
                    case "--trials": trials = int.Parse(Next(args, ref i, "20")); break;
                    case "--monsters": monsters = int.Parse(Next(args, ref i, "1")); break;
                    case "--max-ticks": maxTicks = int.Parse(Next(args, ref i, "3000")); break;
                    case "--seed": seed = ulong.Parse(Next(args, ref i, "20261030")); break;
                    case "--weapon": weaponId = Next(args, ref i, ""); break;
                    case "--armor": armorId = Next(args, ref i, ""); break;
                    case "--trinket": trinketId = Next(args, ref i, ""); break;
                    case "--probe": probe = true; break;
                    case "--probe-radius": probeRadius = int.Parse(Next(args, ref i, "512")); break;
                    case "--boss": boss = true; break;
                    case "--level": level = int.Parse(Next(args, ref i, "0")); break;
                    case "--help":
                    case "-h":
                        Console.WriteLine("BalanceSim --data <dir> --trials N --monsters N --max-ticks N " +
                            "--seed N --weapon item:id [--armor item:id] [--trinket item:id] " +
                            "[--level N] [--boss]");
                        return 0;
                }
            }

            if (probe) return RunProbe(dataDir, seed, probeRadius);

            int wins = 0, losses = 0, timeouts = 0, setupFailures = 0;
            long totalTicks = 0;
            var sw = Stopwatch.StartNew();
            for (int t = 0; t < trials; t++)
            {
                int outcome = RunTrial(dataDir, seed + (ulong)t, weaponId, armorId, trinketId,
                    level, boss, monsters, maxTicks, t == 0, out int ticks);
                totalTicks += ticks;
                if (outcome == 0) wins++;
                else if (outcome == 1) losses++;
                else if (outcome == 2) timeouts++;
                else setupFailures++; // 场景搭建失败,不计入胜负
            }
            sw.Stop();

            Console.WriteLine($"[Balance] trials={trials} monsters={monsters} weapon={weaponId} " +
                $"armor={armorId} trinket={trinketId} level={level} boss={boss}");
            Console.WriteLine($"[Balance] wins={wins} losses={losses} timeouts={timeouts} " +
                $"setupFailures={setupFailures} " +
                $"winRate={(trials > 0 ? (100.0 * wins / trials).ToString("F1") : "0")}% " +
                $"avgTicks={(trials > 0 ? (totalTicks / (double)trials).ToString("F1") : "0")} " +
                $"elapsed={sw.ElapsedMilliseconds}ms");
            if (setupFailures > 0) return 2;
            return wins == trials ? 0 : 1;
        }

        /// <summary>单次战斗:0 = 胜,1 = 负,2 = 超时。</summary>
        private static int RunTrial(string dataDir, ulong runSeed, string weaponId, string armorId,
            string trinketId, int level, bool boss, int monsters, int maxTicks, bool verbose, out int ticks)
        {
            ticks = 0;
            SimEngine engine = SimEngine.Create(dataDir, runSeed);
            // Boss 场景把开档测试哥布林放远,避免干扰 1v1。
            engine.StartNewGame(new Cell(0, 0), boss ? new Cell(512, 512) : new Cell(1, 0));
            EntityId player = engine.Player;
            if (!player.IsValid) return 1;

            GrantKnowledge(engine, player, "knowledge:smithing");
            GrantAndEquip(engine, player, weaponId);
            GrantAndEquip(engine, player, armorId);
            GrantAndEquip(engine, player, trinketId);
            if (weaponId.Length > 0 || armorId.Length > 0 || trinketId.Length > 0) engine.Tick();

            // 目标等级:小步授予经验直到达到(避免一次性经验溢出曲线)。
            for (int step = 0; step < 1000 && engine.Entities.LevelOf(player) < level; step++)
            {
                var exp = new ExpGrantPayload(100, 0);
                uint eh = engine.Arena.Alloc(exp);
                engine.Bus.Publish(SimEvent.Directed(EventIds.ExpGrantRequest, player, default,
                    Fp32.FromInt(100), eh));
                engine.Tick();
            }
            if (verbose)
            {
                Console.WriteLine($"[Balance] player level={engine.Entities.LevelOf(player)} " +
                    $"exp={engine.Entities.ExpOf(player)} maxHp={engine.Entities.GetMaxHp(player)} " +
                    $"attack={engine.Entities.GetStat(player, StatKey.Attack)}");
            }

            var enemies = new List<EntityId>();
            if (boss)
            {
                EntityId bossId = engine.SpawnBoss(new Cell(3, 0));
                if (bossId.IsValid) enemies.Add(bossId);
            }
            else
            {
                if (engine.Monster.IsValid) enemies.Add(engine.Monster);
                for (int m = 1; m < monsters; m++)
                {
                    EntityId extra = engine.SpawnMonster(new Cell(2 + m, 0));
                    if (extra.IsValid) enemies.Add(extra);
                }
            }

            if (enemies.Count == 0) return 3; // 场景搭建失败(Boss/怪物未生成),不能算胜利
            EntityId target = default;
            while (ticks < maxTicks && engine.Entities.IsAlive(player))
            {
                bool anyAlive = false;
                if (!target.IsValid || !engine.Entities.IsAlive(target))
                {
                    target = default;
                    for (int i = 0; i < enemies.Count; i++)
                        if (engine.Entities.IsAlive(enemies[i])) { target = enemies[i]; break; }
                }
                for (int i = 0; i < enemies.Count; i++)
                    if (engine.Entities.IsAlive(enemies[i])) { anyAlive = true; break; }
                if (!anyAlive) break;

                if (target.IsValid)
                    engine.EnqueueCommand(new SimCommand(CommandIds.BasicAttack, player, (int)target.Value, 0));
                engine.Tick();
                ticks++;
            }

            if (!engine.Entities.IsAlive(player)) return 1;
            for (int i = 0; i < enemies.Count; i++)
                if (engine.Entities.IsAlive(enemies[i])) return 2;
            return 0;
        }

        private static int RunProbe(string dataDir, ulong seed, int probeRadius)
        {
            SimEngine engine = SimEngine.Create(dataDir, seed);
            engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));
            int grass = 0, stone = 0, water = 0, other = 0;
            var biomeCounts = new Dictionary<ushort, int>();
            for (int y = -probeRadius; y <= probeRadius; y += 4)
                for (int x = -probeRadius; x <= probeRadius; x += 4)
                {
                    var c = new Cell(x, y);
                    ushort b = engine.WorldCore.NaturalBase(c);
                    if (b == DomainWorld.BlockIds.Grass) grass++;
                    else if (b == DomainWorld.BlockIds.Stone) stone++;
                    else if (b == DomainWorld.BlockIds.Water) water++;
                    else other++;
                    ushort biome = engine.WorldCore.BiomeAt(c);
                    biomeCounts[biome] = biomeCounts.TryGetValue(biome, out int n) ? n + 1 : 1;
                }
            int total = grass + stone + water + other;
            Console.WriteLine($"[Probe] r={probeRadius} total={total} grass={grass} stone={stone} water={water} other={other}");
            Console.WriteLine($"[Probe] water={(100.0 * water / Math.Max(1, total)).ToString("F2")}% " +
                $"stone={(100.0 * stone / Math.Max(1, total)).ToString("F2")}%");
            foreach (KeyValuePair<ushort, int> kv in biomeCounts)
                Console.WriteLine($"[Probe] biome {kv.Key}: {kv.Value}");
            return 0;
        }

        /// <summary>授予知识(装备门槛用;不存在 = 跳过)。</summary>
        private static void GrantKnowledge(SimEngine engine, EntityId player, string id)
        {
            ushort knowledge = engine.Content.KnowledgeIdOf(id);
            if (knowledge == 0) return;
            var payload = new KnowledgePayload(knowledge, KnowledgeSources.Quest);
            engine.Arena.Reset();
            uint h = engine.Arena.Alloc(payload);
            engine.Bus.Publish(SimEvent.Directed(EventIds.KnowledgeGrantRequest, player, player,
                Fp32.Zero, h));
        }

        /// <summary>授予并装备一件物品(ID 为空/不存在 = 跳过)。</summary>
        private static void GrantAndEquip(SimEngine engine, EntityId player, string id)
        {
            if (id.Length == 0) return;
            ushort item = engine.Content.ItemIdOf(id);
            if (item == 0) return;
            engine.GrantItem(player, item, 1);
            engine.Tick(); // 冲刷 0x168,物品进入背包后才能装备
            engine.EnqueueCommand(new SimCommand(CommandIds.Equip, player, item, 0));
            engine.Tick();
        }

        private static string Next(string[] args, ref int i, string fallback)
            => i + 1 < args.Length ? args[++i] : fallback;
    }
}
