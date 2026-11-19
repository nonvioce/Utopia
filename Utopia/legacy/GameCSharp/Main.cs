using System.Threading.Tasks;
using GameCore;
using Godot;
using SimCore.Infra;
using SimCore.Mech;

namespace Utopia.Presentation
{
    /// <summary>
    /// M0 表现层场景根(07 §7.1 场景树):代码装配避免场景文件与资源引用漂移。
    /// 顺序:SimBridge(宿主)→ WorldView(地形/装饰)→ EntitiesView → Vfx → Camera → Audio → UI/HUD → Input。
    /// </summary>
    public partial class Main : Node
    {
        private string? _shotPath;
        private bool _demo;
        private bool _inputDemo;
        private bool _deathDemo;
        private bool _m1Demo;
        private bool _loadDemo;
        private SimViewBridge? _bridge;
        private InputRouter? _input;

        public override void _Ready()
        {
            DisplayServer.WindowSetTitle("Utopia · M1 前期生存");

            // 开发自检:--shot=<png> 运行 4 秒后截图并退出;
            // --demo 自动跑一遍采集/战斗/建造/存读档并截图(用于 M0 验收)。
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--shot=", System.StringComparison.Ordinal))
                    _shotPath = arg.Substring("--shot=".Length);
                else if (arg == "--demo") _demo = true;
                else if (arg == "--input-demo") _inputDemo = true;
                else if (arg == "--death-demo") _deathDemo = true;
                else if (arg == "--m1-demo") _m1Demo = true;
                else if (arg == "--load-demo") _loadDemo = true;
            }

            var bridge = new SimViewBridge { Name = "SimBridge" };
            AddChild(bridge);
            _bridge = bridge;

            var world = new WorldView { Name = "WorldView" };
            AddChild(world);
            world.Initialize(bridge);

            var entities = new EntitiesView { Name = "EntitiesView" };
            AddChild(entities);
            entities.Initialize(bridge);

            var vfx = new VfxLayer { Name = "VfxLayer" };
            AddChild(vfx);
            vfx.Initialize(bridge);

            var camera = new CameraRig { Name = "Camera" };
            AddChild(camera);
            camera.Initialize(bridge);

            var audio = new AudioDirector { Name = "Audio" };
            AddChild(audio);
            audio.Initialize(bridge);

            var uiLayer = new CanvasLayer { Name = "UI" };
            AddChild(uiLayer);
            var hud = new Hud { Name = "Hud" };
            uiLayer.AddChild(hud);
            hud.Initialize(bridge);

            var input = new InputRouter { Name = "InputRouter" };
            AddChild(input);
            input.Initialize(bridge, world, hud);
            _input = input;

            if (_loadDemo)
            {
                _ = RunLoadDemo();
            }
            else if (_m1Demo)
            {
                _ = RunM1Demo();
            }
            else if (_deathDemo)
            {
                _ = RunDeathDemo();
            }
            else if (_inputDemo)
            {
                _ = RunInputDemo();
            }
            else if (_demo)
            {
                _ = RunDemo();
            }
            else if (_shotPath != null)
            {
                var timer = new Timer { WaitTime = 4.0, OneShot = true };
                AddChild(timer);
                timer.Timeout += CaptureScreenshot;
                timer.Start();
            }
        }

        /// <summary>M0 自动验收:采集 → 战斗(平 A + 火球) → 建造 → 存读档 → 截图。</summary>
        private async Task RunDemo()
        {
            await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
            SimViewBridge b = _bridge!;
            if (b.Engine == null)
            {
                GD.PushError("[Demo] SimCore 未启动: " + b.FatalError);
                GetTree().Quit(1);
                return;
            }

            GD.Print($"[Demo] 开始 玩家={b.PlayerCell} 怪物={b.Engine.Monster} 金币={b.CountItem(b.Engine.Content.ItemIdOf("item:gold"))}");

            // 1) 采集最近的浆果丛/矿脉
            Cell gatherCell = FindGatherable(b.PlayerCell, 10);
            if (gatherCell.X != int.MinValue)
            {
                await MoveWithin(b, gatherCell, 2, 6.0);
                b.Gather(gatherCell, FindTool(b));
                await Wait(1.2);
                GD.Print($"[Demo] 采集 cell={gatherCell} 计数={b.GatherCount} 浆果={b.CountItem(b.Engine.Content.ItemIdOf("item:berry"))} 石头={b.CountItem(b.Engine.Content.ItemIdOf("item:stone_ore"))}");
            }
            else GD.Print("[Demo] 附近无采集物(种子地形)");

            // 2) 战斗:锁定最近的哥布林,平 A + 火球
            EntityId target = NearestMonster(b);
            if (!target.IsValid)
            {
                target = b.Engine.SpawnMonster(new Cell(b.PlayerCell.X + 4, b.PlayerCell.Y));
                await Wait(0.3);
            }
            GD.Print($"[Demo] 目标={target}");
            for (int i = 0; i < 24 && b.Engine.Entities.IsAlive(target); i++)
            {
                Cell tp = CellOf(b, target);
                Cell pp = b.PlayerCell;
                int dist = System.Math.Max(System.Math.Abs(tp.X - pp.X), System.Math.Abs(tp.Y - pp.Y));
                if (dist > 1) b.MoveTo(tp);
                else
                {
                    b.BasicAttack(target);
                    if (i % 6 == 3) b.CastSkill(0, b.FacingDir8);
                }
                await Wait(0.25);
            }
            GD.Print($"[Demo] 战斗结束 存活={b.Engine.Entities.IsAlive(target)} 命中={b.HitCount} 击杀={b.KillCount} 掉落事件={b.LootCount} 转移={b.TransferCount} 金币={b.CountItem(b.Engine.Content.ItemIdOf("item:gold"))}");

            // 3) 建造 + 挖掘(木地板;选一个可放置的草地格)
            Cell buildCell = FindPlaceable(b);
            b.PlaceBlock(buildCell, WorldView.WoodBlockId);
            await Wait(0.4);
            GD.Print($"[Demo] 建造 cell={buildCell} block={b.GetBlock(buildCell)} 覆盖={b.TryGetOverride(buildCell, out ushort ov)}/{ov} 方块变更={b.BlockChangeCount}");

            // 4) 存读档
            b.SaveSlot(1);
            await Wait(0.3);
            b.LoadSlot(1);
            await Wait(0.5);
            GD.Print($"[Demo] 存读档完成 金币={b.CountItem(b.Engine.Content.ItemIdOf("item:gold"))} tick={b.TickCount}");

            // 5) 截图
            await Wait(0.8);
            string path = _shotPath ?? "Y:/Utopia/artifacts/demo_shot.png";
            Error err = SaveScreenshot(path);
            GD.Print($"[Demo] 截图 {path} -> {err} FPS={Engine.GetFramesPerSecond()}");
            GetTree().Quit();
        }

        /// <summary>读档自检:直接读取槽 1 并打印结果(排查表现层读档链路)。</summary>
        private async Task RunLoadDemo()
        {
            await ToSignal(GetTree().CreateTimer(1.2), SceneTreeTimer.SignalName.Timeout);
            SimViewBridge b = _bridge!;
            if (b.Engine == null)
            {
                GD.PushError("[LoadDemo] SimCore 未启动: " + b.FatalError);
                GetTree().Quit(1);
                return;
            }
            bool ok = b.LoadSlot(1);
            await Wait(0.5);
            GD.Print($"[LoadDemo] ok={ok} tick={b.TickCount} player={b.Engine.Player} cell={b.PlayerCell} alive={b.PlayerAlive} fatal={b.FatalError}");
            GetTree().Quit(ok ? 0 : 1);
        }

        /// <summary>M1 自检:读书→锻造→装备→建造→篝火保暖→抓捕→存读档全链路。</summary>
        private async Task RunM1Demo()
        {
            await ToSignal(GetTree().CreateTimer(1.2), SceneTreeTimer.SignalName.Timeout);
            SimViewBridge b = _bridge!;
            if (b.Engine == null)
            {
                GD.PushError("[M1Demo] SimCore 未启动: " + b.FatalError);
                GetTree().Quit(1);
                return;
            }
            SimCore.Infra.EntityId p = b.Engine.Player;
            SimCore.Content.ContentDB c = b.Engine.Content;

            // 1) 读书解锁锻造 → 装备铁剑
            ushort book = c.ItemIdOf("item:book_smithing");
            ushort sword = c.ItemIdOf("item:iron_sword");
            b.Engine.GrantItem(p, book, 1);
            b.Engine.GrantItem(p, sword, 1);
            b.Use(book);
            await Wait(0.3);
            bool knowsSmithing = b.HasKnowledge("knowledge:smithing");
            b.Equip(sword);
            await Wait(0.3);
            GD.Print($"[M1Demo] 知识={knowsSmithing} 武器={b.Equipped(1)} 攻击={b.Engine.Entities.GetStat(p, SimCore.Components.StatKey.Attack).ToIntRounded()}");

            // 2) 合成篝火并放置(保暖)
            ushort wood = c.ItemIdOf("item:wood");
            ushort ore = c.ItemIdOf("item:stone_ore");
            ushort campfire = c.ItemIdOf("item:campfire");
            b.Engine.GrantItem(p, wood, 6);
            b.Engine.GrantItem(p, ore, 4);
            b.Craft(c.RecipeIdOf("recipe:campfire"));
            await Wait(3.2); // 60 tick 工时
            int campfires = b.CountItem(campfire);
            Cell fireCell = FindPlaceable(b);
            b.PlaceBlock(fireCell, 6);
            await Wait(0.5);
            GD.Print($"[M1Demo] 篝火合成={campfires} 放置格={fireCell} 方块={b.GetBlock(fireCell)} 剩余={b.CountItem(campfire)} 体感={b.PlayerAmbientTemp:0.0}℃");

            // 3) 建造木地板(消耗/返还)
            ushort floor = c.ItemIdOf("item:wood_floor");
            int before = b.CountItem(floor);
            Cell floorCell = FindPlaceable(b);
            b.PlaceBlock(floorCell, 5);
            await Wait(0.4);
            GD.Print($"[M1Demo] 建造 格={floorCell} 方块={b.GetBlock(floorCell)} 地板 {before}->{b.CountItem(floor)}");
            b.RemoveBlock(floorCell);
            await Wait(0.4);
            GD.Print($"[M1Demo] 拆除 方块={b.GetBlock(floorCell)} 地板={b.CountItem(floor)}");

            // 4) 抓捕
            ushort net = c.ItemIdOf("item:capture_net");
            b.Engine.GrantItem(p, net, 10);
            SimCore.Infra.EntityId monster = b.Engine.Monster;
            if (monster.IsValid)
            {
                b.Engine.World.Get<SimCore.Components.CompStats>(monster).Hp = SimCore.Infra.Fp32.One;
                for (int i = 0; i < 10 && !b.IsTamed(monster); i++)
                {
                    b.Tame(monster, net);
                    await Wait(0.15);
                }
                GD.Print($"[M1Demo] 抓捕 目标={monster} 结果={b.IsTamed(monster)}");
            }

            // 5) 存读档全量往返(走 InputRouter 的 F5/F9 键位路径,与真实按键一致)
            ulong tick = b.TickCount;
            Cell cell = b.PlayerCell;
            InputRouter input = _input!;
            input.DebugKey(Key.F5);
            await Wait(0.4);
            input.DebugKey(Key.F9);
            await Wait(0.8);
            GD.Print($"[M1Demo] 存读档 tick {tick}->{b.TickCount} 位置 {cell}->{b.PlayerCell} 武器={b.Equipped(1)} 知识={b.HasKnowledge("knowledge:smithing")}");

            await Wait(0.5);
            string path = _shotPath ?? "Y:/Utopia/artifacts/m1_demo.png";
            GD.Print($"[M1Demo] 截图 {path} -> {SaveScreenshot(path)}");
            GetTree().Quit();
        }

        /// <summary>M0 死亡/重生自检:致死伤害 → HUD 死亡态 → Enter 重开新种子。</summary>
        private async Task RunDeathDemo()
        {
            await ToSignal(GetTree().CreateTimer(1.2), SceneTreeTimer.SignalName.Timeout);
            SimViewBridge b = _bridge!;
            InputRouter input = _input!;
            if (b.Engine == null) { GetTree().Quit(1); return; }

            int hpBefore = b.Engine.World.Get<SimCore.Components.CompStats>(b.Engine.Player).Hp.ToIntRounded();
            b.Engine.Arena.Reset();
            var dmg = new DamagePayload(DamageType.True, 0);
            uint h = b.Engine.Arena.Alloc(dmg);
            b.Engine.Bus.Publish(SimEvent.Directed(EventIds.DamageRequest, b.Engine.Player, default, Fp32.FromInt(9999), h));
            await Wait(0.5);
            bool exists = b.Engine.World.Exists(b.Engine.Player);
            int hpAfter = exists
                ? b.Engine.World.Get<SimCore.Components.CompStats>(b.Engine.Player).Hp.ToIntRounded()
                : -1;
            GD.Print($"[DeathDemo] 死亡后 alive={b.PlayerAlive} exists={exists} hp={hpBefore}->{hpAfter} tick={b.TickCount}");

            input.DebugKey(Key.Enter);
            await Wait(1.0);
            GD.Print($"[DeathDemo] 重生后 alive={b.PlayerAlive} cell={b.PlayerCell} tick={b.TickCount}");

            await Wait(0.5);
            string path = _shotPath ?? "Y:/Utopia/artifacts/death_demo.png";
            Error err = SaveScreenshot(path);
            GD.Print($"[DeathDemo] 截图 {path} -> {err}");
            GetTree().Quit();
        }

        /// <summary>M0 输入自检:走 InputRouter 的按键/点击路径(建造→挖掘→右键采集→左键攻击)。</summary>
        private async Task RunInputDemo()
        {
            await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
            SimViewBridge b = _bridge!;
            InputRouter input = _input!;
            if (b.Engine == null)
            {
                GD.PushError("[InputDemo] SimCore 未启动: " + b.FatalError);
                GetTree().Quit(1);
                return;
            }

            // 建造:B → 点击可放置格
            Cell build = FindPlaceable(b);
            input.DebugKey(Key.B);
            input.DebugClickAt(build, rightClick: false);
            await Wait(0.4);
            bool placed = b.TryGetOverride(build, out ushort placedBlock) && placedBlock == WorldView.WoodBlockId;
            GD.Print($"[InputDemo] 建造 点击={build} 结果={placed} block={placedBlock}");

            // 挖掘:X → 点击同一格
            input.DebugKey(Key.X);
            input.DebugClickAt(build, rightClick: false);
            await Wait(0.4);
            bool removed = !b.TryGetOverride(build, out _);
            GD.Print($"[InputDemo] 挖掘 点击={build} 结果={removed}");
            input.DebugKey(Key.Escape);

            // 右键采集
            Cell gather = FindGatherable(b.PlayerCell, 10);
            if (gather.X != int.MinValue)
            {
                await MoveWithin(b, gather, 2, 6.0);
                int before = b.GatherCount;
                input.DebugClickAt(gather, rightClick: true);
                await Wait(1.2);
                GD.Print($"[InputDemo] 右键采集 cell={gather} 新增={b.GatherCount - before} 总计={b.GatherCount}");
            }

            // 左键攻击:先走到目标旁,再点击目标格
            EntityId target = NearestMonster(b);
            if (!target.IsValid) target = b.Engine.SpawnMonster(new Cell(b.PlayerCell.X + 4, b.PlayerCell.Y));
            if (target.IsValid)
            {
                int before = b.HitCount;
                input.DebugClickAt(CellOf(b, target), rightClick: false);
                await Wait(4.0); // 目标追踪:自动接近相邻格并平 A
                GD.Print($"[InputDemo] 左键攻击 目标={target} 新增命中={b.HitCount - before} 总计={b.HitCount}");
            }

            await Wait(0.5);
            string path = _shotPath ?? "Y:/Utopia/artifacts/input_demo.png";
            Error err = SaveScreenshot(path);
            GD.Print($"[InputDemo] 截图 {path} -> {err}");
            GetTree().Quit();
        }

        private async Task Wait(double seconds)
        {
            await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
        }

        private Cell FindGatherable(Cell around, int radius)
        {
            SimViewBridge b = _bridge!;
            Cell best = new Cell(int.MinValue, int.MinValue);
            int bestDist = int.MaxValue;
            for (int dx = -radius; dx <= radius; dx++)
            {
                for (int dy = -radius; dy <= radius; dy++)
                {
                    var c = new Cell(around.X + dx, around.Y + dy);
                    ushort block = b.GetBlock(c);
                    if (!b.IsGatherableBlock(block)) continue;
                    int d = dx * dx + dy * dy;
                    if (d < bestDist) { bestDist = d; best = c; }
                }
            }
            return best;
        }

        /// <summary>选一个距玩家 3 格内、已加载、非石头且无覆盖的格(建造演示)。</summary>
        private static Cell FindPlaceable(SimViewBridge b)
        {
            Cell p = b.PlayerCell;
            for (int r = 1; r <= 3; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        if (System.Math.Max(System.Math.Abs(dx), System.Math.Abs(dy)) != r) continue;
                        var c = new Cell(p.X + dx, p.Y + dy);
                        if (!b.IsCellLoaded(c)) continue;
                        if (b.GetBlock(c) == 2) continue;
                        if (b.TryGetOverride(c, out _)) continue;
                        return c;
                    }
                }
            }
            return new Cell(p.X + 1, p.Y);
        }

        private static ushort FindTool(SimViewBridge b)
        {
            ushort id = b.Engine!.Content.ItemIdOf("item:stone_pickaxe");
            return b.CountItem(id) > 0 ? id : (ushort)0;
        }

        private static EntityId NearestMonster(SimViewBridge b)
        {
            SnapshotFrame cur = b.Current;
            Cell p = b.PlayerCell;
            int bestId = 0, bestDist = int.MaxValue;
            for (int i = 0; i < cur.Count; i++)
            {
                if (cur.Ids[i] == b.PlayerIdInt) continue;
                int d = System.Math.Abs(cur.Pos[i * 2] - p.X) + System.Math.Abs(cur.Pos[i * 2 + 1] - p.Y);
                if (d < bestDist) { bestDist = d; bestId = cur.Ids[i]; }
            }
            return bestId == 0 ? default : new EntityId((uint)bestId);
        }

        private static Cell CellOf(SimViewBridge b, EntityId id)
        {
            if (id.IsValid && b.Engine!.World.Exists(id))
                return b.Engine.World.Get<SimCore.Components.CompPosition>(id).Cell;
            return default;
        }

        private async Task MoveWithin(SimViewBridge b, Cell goal, int reach, double timeout)
        {
            double t = 0;
            while (t < timeout)
            {
                Cell p = b.PlayerCell;
                int dist = System.Math.Max(System.Math.Abs(goal.X - p.X), System.Math.Abs(goal.Y - p.Y));
                if (dist <= reach) return;
                b.MoveTo(goal);
                await Wait(0.35);
                t += 0.35;
            }
        }

        private void CaptureScreenshot()
        {
            GD.Print($"[Utopia] screenshot {_shotPath} -> {SaveScreenshot(_shotPath!)}");
            GetTree().Quit();
        }

        /// <summary>截图;headless 渲染器无纹理时返回错误而不抛异常(自检模式安全退出)。</summary>
        private Error SaveScreenshot(string path)
        {
            try
            {
                Texture2D? texture = GetViewport().GetTexture();
                if (texture == null) return Error.Unavailable;
                Image? img = texture.GetImage();
                if (img == null) return Error.Unavailable;
                return img.SavePng(path);
            }
            catch (System.Exception ex)
            {
                GD.PushWarning("截图失败(headless?):" + ex.Message);
                return Error.Unavailable;
            }
        }
    }
}
