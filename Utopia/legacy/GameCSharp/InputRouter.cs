using System;
using GameCore;
using Godot;
using SimCore.Content;
using SimCore.Domain.WorldCore;
using SimCore.Infra;
using SimCore.Mech;
using DomainItem = SimCore.Domain.ItemCore;

namespace Utopia.Presentation
{
    /// <summary>
    /// 设备无关输入(07 §7.3,ADR-0016):键鼠/手柄统一翻译为 C1 命令。
    /// 只做"输入 → 意图",不做合法性判断(合法性在模拟层)。
    ///
    /// M0 键位:WASD 移动;左键攻击/交互;右键移动或采集;
    /// Q/E/R/F 技能槽 0-3(文档 QWER 的 W 与移动冲突,M0 改为 QERF);
    /// B 建造(木地板)、X 挖掘、1-5 使用背包物品、Tab 背包、F3 区块调试、
    /// F5 存档、F9 读档、F10 重开;死亡后 Enter 重生。
    /// </summary>
    public partial class InputRouter : Node2D
    {
        private SimViewBridge _bridge = null!;
        private WorldView _world = null!;
        private Hud? _hud;

        private WorldMode _mode = WorldMode.Normal;
        private int _attackTarget;
        private float _attackTimer;
        private float _moveTimer;
        private int _lastMoveDir = -1;
        private Cell? _pendingGather;
        private ushort _buildBlock = WorldView.WoodBlockId;

        public void Initialize(SimViewBridge bridge, WorldView world, Hud hud)
        {
            _bridge = bridge;
            _world = world;
            _hud = hud;
            ProcessPriority = 10;
            bridge.WorldReset += () =>
            {
                _attackTarget = 0;
                _pendingGather = null;
                _mode = WorldMode.Normal;
                _world.SetMode(WorldMode.Normal);
            };
        }

        public override void _Process(double delta)
        {
            if (_bridge.Engine == null) return;
            float dt = (float)delta;

            if (!_bridge.PlayerAlive)
            {
                _world.ClearHover();
                return;
            }

            // 1. 移动(键盘 + 手柄同一意图)
            int dx = 0, dy = 0;
            if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up)) dy -= 1;
            if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down)) dy += 1;
            if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left)) dx -= 1;
            if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right)) dx += 1;

            float jx = Input.GetJoyAxis(0, JoyAxis.LeftX);
            float jy = Input.GetJoyAxis(0, JoyAxis.LeftY);
            if (Math.Abs(jx) > 0.4f) dx = Math.Sign(jx);
            if (Math.Abs(jy) > 0.4f) dy = Math.Sign(jy);

            if (dx != 0 || dy != 0)
            {
                _attackTarget = 0;
                _pendingGather = null;
                int dir = PresentationMath.Dir8FromVector(dx, dy);
                _moveTimer -= dt;
                if (dir != _lastMoveDir || _moveTimer <= 0f)
                {
                    _lastMoveDir = dir;
                    _moveTimer = 0.35f;
                    Cell p = _bridge.PlayerCell;
                    _bridge.MoveTo(new Cell(p.X + Math.Sign(dx) * 6, p.Y + Math.Sign(dy) * 6));
                }
            }
            else _lastMoveDir = -1;

            // 2. 锁定目标(左键/空格):近身平 A,远则追击
            if (_attackTarget != 0)
            {
                var target = new EntityId((uint)_attackTarget);
                if (!_bridge.Engine.Entities.IsAlive(target) || _bridge.IsTamed(target))
                {
                    _attackTarget = 0;
                }
                else
                {
                    Cell tp = CellOf(target);
                    Cell pp = _bridge.PlayerCell;
                    int dist = Math.Max(Math.Abs(tp.X - pp.X), Math.Abs(tp.Y - pp.Y));
                    _attackTimer -= dt;
                    if (dist <= 1)
                    {
                        if (_attackTimer <= 0f)
                        {
                            _attackTimer = 0.30f;
                            _bridge.BasicAttack(target);
                        }
                    }
                    else if (_attackTimer <= 0f)
                    {
                        _attackTimer = 0.45f;
                        _bridge.MoveTo(ApproachCell(pp, tp));
                    }
                }
            }

            // 3. 待采集目标:进入 2 格内自动发 Gather
            if (_pendingGather.HasValue)
            {
                Cell c = _pendingGather.Value;
                ushort block = _bridge.GetBlock(c);
                if (!_bridge.IsGatherableBlock(block)) _pendingGather = null;
                else
                {
                    Cell pp = _bridge.PlayerCell;
                    if (Math.Max(Math.Abs(c.X - pp.X), Math.Abs(c.Y - pp.Y)) <= 2)
                    {
                        _bridge.Gather(c, FindBestTool());
                        _pendingGather = null;
                    }
                }
            }

            // 4. 悬停高亮
            Vector2 mouse = GetGlobalMousePosition();
            var cell = new Cell(PresentationMath.PixelToCell(mouse.X), PresentationMath.PixelToCell(mouse.Y));
            bool valid = IsCellValid(cell);
            _world.SetHoverCell(cell, valid);
        }

        private bool IsCellValid(Cell cell)
        {
            if (!_bridge.IsCellLoaded(cell)) return false;
            Cell p = _bridge.PlayerCell;
            int dist = Math.Max(Math.Abs(cell.X - p.X), Math.Abs(cell.Y - p.Y));
            if (_mode == WorldMode.Build)
            {
                bool overridden = _bridge.TryGetOverride(cell, out _);
                bool hasMaterial = _bridge.Engine != null
                    && _bridge.Engine.Items.FindPlaceableForBlock(_bridge.PlayerId, _buildBlock) != 0;
                return hasMaterial && dist <= WorldCore.BuildReach && !overridden
                    && _bridge.GetBlock(cell) != BlockIds.Stone;
            }
            if (_mode == WorldMode.Dig)
            {
                // 只允许拆除玩家放置的实体方块;Air 覆盖(已采空格)不可"挖回"自然地形(M1 防刷)
                return _bridge.TryGetOverride(cell, out ushort over) && over != BlockIds.Air;
            }
            return true;
        }

        public override void _UnhandledInput(InputEvent @event)
        {
            if (_bridge.Engine == null) return;

            if (@event is InputEventKey key && key.Pressed && !key.Echo)
            {
                // M1:编辑器内运行时 F5/F9 可能被编辑器快捷键抢占;提供 Ctrl+S / Ctrl+L 备用
                if (key.CtrlPressed)
                {
                    Key code = key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;
                    if (code == Key.S) { _bridge.SaveSlot(1); return; }
                    if (code == Key.L) { _bridge.LoadSlot(1); return; }
                }
                HandleKey(key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode);
                return;
            }

            if (@event is InputEventMouseButton mb && mb.Pressed)
            {
                if (!_bridge.PlayerAlive) return;
                if (mb.ButtonIndex == MouseButton.Left) HandleLeftClick();
                else if (mb.ButtonIndex == MouseButton.Right) HandleRightClick();
            }
        }

        private void HandleKey(Key key)
        {
            switch (key)
            {
                case Key.F5:
                    _bridge.SaveSlot(1);
                    return;
                case Key.F8:
                    _bridge.LoadSlot(2); // 自动存档槽
                    return;
                case Key.F9:
                    _bridge.LoadSlot(1);
                    return;
                case Key.F10:
                    _bridge.Restart();
                    return;
                case Key.F3:
                    _world.ToggleDebug();
                    return;
                case Key.Tab:
                    _hud?.ToggleInventory();
                    return;
                case Key.C:
                    _hud?.ToggleCraft();
                    return;
                case Key.Enter:
                    if (!_bridge.PlayerAlive) _bridge.Restart();
                    return;
                case Key.Escape:
                    _hud?.ClosePanels();
                    SetMode(WorldMode.Normal);
                    _attackTarget = 0;
                    _pendingGather = null;
                    return;
            }

            if (!_bridge.PlayerAlive) return;

            switch (key)
            {
                case Key.B:
                    if (_mode != WorldMode.Build) SelectFirstBuildBlock();
                    SetMode(_mode == WorldMode.Build ? WorldMode.Normal : WorldMode.Build);
                    break;
                case Key.Z:
                    CycleBuildBlock();
                    break;
                case Key.X:
                    SetMode(_mode == WorldMode.Dig ? WorldMode.Normal : WorldMode.Dig);
                    break;
                case Key.T:
                    TameNearest();
                    break;
                case Key.Q:
                    CastSkill(0);
                    break;
                case Key.E:
                    CastSkill(1);
                    break;
                case Key.R:
                    CastSkill(2);
                    break;
                case Key.F:
                    CastSkill(3);
                    break;
                case Key.Space:
                    _attackTarget = FindNearestMonster(6);
                    break;
                case Key.Key1:
                case Key.Key2:
                case Key.Key3:
                case Key.Key4:
                case Key.Key5:
                    UseInventorySlot((int)key - (int)Key.Key1);
                    break;
            }
        }

        private void CastSkill(int slot)
        {
            if (slot >= PlayerSkillCount()) return;
            _bridge.CastSkill(slot, _bridge.FacingDir8);
        }

        private int PlayerSkillCount()
        {
            if (_bridge.Engine == null) return 0;
            EntityId p = _bridge.PlayerId;
            if (!_bridge.Engine.World.Has<SimCore.Components.CompSkills>(p)) return 0;
            return _bridge.Engine.World.Get<SimCore.Components.CompSkills>(p).Count;
        }

        private void UseInventorySlot(int index)
        {
            Span<DomainItem.ItemStackView> stacks = stackalloc DomainItem.ItemStackView[DomainItem.ItemCore.MaxSlots];
            int n = _bridge.CopyInventory(stacks);
            if (index >= n)
            {
                _hud?.Toast("该背包格为空");
                return;
            }
            ushort itemId = stacks[index].ItemId;
            _bridge.Use(itemId); // 食物/药物/书本/装备统一由 UseItem 路由(M1)
        }

        private void HandleLeftClick()
        {
            Vector2 mouse = GetGlobalMousePosition();
            HandleLeftClickAt(new Cell(PresentationMath.PixelToCell(mouse.X), PresentationMath.PixelToCell(mouse.Y)));
        }

        private void HandleLeftClickAt(Cell cell)
        {
            if (!_bridge.IsCellLoaded(cell)) return;

            if (_mode == WorldMode.Build)
            {
                if (IsCellValid(cell)) _bridge.PlaceBlock(cell, _buildBlock);
                else _hud?.Toast("此处不能建造(距离/阻挡/已占用/缺少方块材料)");
                return;
            }
            if (_mode == WorldMode.Dig)
            {
                if (IsCellValid(cell)) _bridge.RemoveBlock(cell);
                else _hud?.Toast("此处没有可拆除的玩家方块");
                return;
            }

            int entityId = FindEntityAt(cell);
            if (entityId != 0)
            {
                var id = new EntityId((uint)entityId);
                if (_bridge.IsTamed(id))
                {
                    _hud?.Toast("这是你的伙伴");
                    return;
                }
                _attackTarget = entityId;
                _attackTimer = 0f;
                _pendingGather = null;
                return;
            }

            CompoundGatherOrMove(cell);
        }

        private void HandleRightClick()
        {
            Vector2 mouse = GetGlobalMousePosition();
            HandleRightClickAt(new Cell(PresentationMath.PixelToCell(mouse.X), PresentationMath.PixelToCell(mouse.Y)));
        }

        private void HandleRightClickAt(Cell cell)
        {
            if (!_bridge.IsCellLoaded(cell)) return;
            _attackTarget = 0;

            // M1 抓捕:右键生物 + 携带捕兽网 → TameAttempt
            int entityId = FindEntityAt(cell);
            if (entityId != 0)
            {
                var target = new EntityId((uint)entityId);
                if (_bridge.IsTamed(target))
                {
                    _hud?.Toast("它已被驯服");
                    return;
                }
                TryTame(target);
                return;
            }

            CompoundGatherOrMove(cell);
        }

        private void TameNearest()
        {
            int id = FindNearestMonster(6);
            if (id == 0)
            {
                _hud?.Toast("附近没有可抓捕的生物");
                return;
            }
            TryTame(new EntityId((uint)id));
        }

        private void TryTame(EntityId target)
        {
            ushort net = FindCaptureTool();
            if (net == 0)
            {
                _hud?.Toast("需要捕兽网(右键生物抓捕)");
                return;
            }
            Cell tp = CellOf(target);
            Cell pp = _bridge.PlayerCell;
            if (GridMath.Chebyshev(tp, pp) > 3)
            {
                _hud?.Toast("距离太远,先靠近目标");
                _bridge.MoveTo(tp);
                return;
            }
            _bridge.Tame(target, net);
        }

        /// <summary>背包内首个抓捕道具(0 = 无)。</summary>
        private ushort FindCaptureTool()
        {
            if (_bridge.Engine == null) return 0;
            Span<DomainItem.ItemStackView> stacks = stackalloc DomainItem.ItemStackView[DomainItem.ItemCore.MaxSlots];
            int n = _bridge.CopyInventory(stacks);
            for (int i = 0; i < n; i++)
            {
                if (!_bridge.Engine.Content.TryGetItem(stacks[i].ItemId, out ItemDto dto)) continue;
                if ((dto.Tags & ItemTags.Capture) != 0) return stacks[i].ItemId;
            }
            return 0;
        }

        /// <summary>建造方块选择:从背包可放置物品取首个方块 ID。</summary>
        private void SelectFirstBuildBlock()
        {
            ushort block = FirstPlaceableBlock();
            if (block != 0) _buildBlock = block;
        }

        /// <summary>Z:在携带的可放置物品之间轮换方块。</summary>
        private void CycleBuildBlock()
        {
            if (_bridge.Engine == null) return;
            Span<DomainItem.ItemStackView> stacks = stackalloc DomainItem.ItemStackView[DomainItem.ItemCore.MaxSlots];
            int n = _bridge.CopyInventory(stacks);
            var blocks = new System.Collections.Generic.List<ushort>(4);
            for (int i = 0; i < n; i++)
            {
                if (!_bridge.Engine.Content.TryGetItem(stacks[i].ItemId, out ItemDto dto)) continue;
                if (dto.MainCategory != ItemCategory.Placeable || dto.BlockId == 0) continue;
                if (!blocks.Contains(dto.BlockId)) blocks.Add(dto.BlockId);
            }
            if (blocks.Count == 0)
            {
                _hud?.Toast("没有可放置的方块(合成木地板/石砖/篝火)");
                return;
            }
            int index = blocks.IndexOf(_buildBlock);
            _buildBlock = blocks[(index + 1) % blocks.Count];
            _hud?.Toast($"建造方块:{GameText.TerrainName(_buildBlock)}");
        }

        private ushort FirstPlaceableBlock()
        {
            if (_bridge.Engine == null) return 0;
            Span<DomainItem.ItemStackView> stacks = stackalloc DomainItem.ItemStackView[DomainItem.ItemCore.MaxSlots];
            int n = _bridge.CopyInventory(stacks);
            for (int i = 0; i < n; i++)
            {
                if (!_bridge.Engine.Content.TryGetItem(stacks[i].ItemId, out ItemDto dto)) continue;
                if (dto.MainCategory == ItemCategory.Placeable && dto.BlockId != 0) return dto.BlockId;
            }
            return 0;
        }

        /// <summary>开发自检入口:按格触发与鼠标一致的选择/建造/采集逻辑(--input-demo)。</summary>
        public void DebugClickAt(Cell cell, bool rightClick)
        {
            if (rightClick) HandleRightClickAt(cell);
            else HandleLeftClickAt(cell);
        }

        /// <summary>开发自检入口:按键处理(与 _UnhandledInput 同一路径)。</summary>
        public void DebugKey(Key key) => HandleKey(key);

        private void CompoundGatherOrMove(Cell cell)
        {
            ushort block = _bridge.GetBlock(cell);
            if (_bridge.IsGatherableBlock(block))
            {
                Cell p = _bridge.PlayerCell;
                if (Math.Max(Math.Abs(cell.X - p.X), Math.Abs(cell.Y - p.Y)) <= 2)
                {
                    _bridge.Gather(cell, FindBestTool());
                    _pendingGather = null;
                }
                else
                {
                    _pendingGather = cell;
                    _bridge.MoveTo(cell);
                }
                return;
            }
            _pendingGather = null;
            _bridge.MoveTo(cell);
        }

        private void SetMode(WorldMode mode)
        {
            _mode = mode;
            _world.SetMode(mode);
            _hud?.Toast(mode switch
            {
                WorldMode.Build => $"建造模式:{GameText.TerrainName(_buildBlock)}(B 退出 / Z 换方块)",
                WorldMode.Dig => "挖掘模式:左键拆除玩家方块(X/Esc 退出)",
                _ => "常规模式",
            });
        }

        private int FindEntityAt(Cell cell)
        {
            SnapshotFrame cur = _bridge.Current;
            for (int i = 0; i < cur.Count; i++)
            {
                if (cur.Ids[i] == _bridge.PlayerIdInt) continue;
                if (cur.Pos[i * 2] == cell.X && cur.Pos[i * 2 + 1] == cell.Y) return cur.Ids[i];
            }
            return 0;
        }

        private int FindNearestMonster(int range)
        {
            SnapshotFrame cur = _bridge.Current;
            Cell p = _bridge.PlayerCell;
            int best = 0;
            int bestDist = range + 1;
            for (int i = 0; i < cur.Count; i++)
            {
                if (cur.Ids[i] == _bridge.PlayerIdInt) continue;
                if (_bridge.IsTamed(new EntityId((uint)cur.Ids[i]))) continue;
                int d = Math.Max(Math.Abs(cur.Pos[i * 2] - p.X), Math.Abs(cur.Pos[i * 2 + 1] - p.Y));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = cur.Ids[i];
                }
            }
            return best;
        }

        /// <summary>追击落点:目标 8 邻域内离玩家最近的可行格(避免与目标叠格)。</summary>
        private Cell ApproachCell(Cell from, Cell to)
        {
            if (from == to) return to;
            Span<Cell> neighbors = stackalloc Cell[8];
            int n = GridMath.Neighbors8(to, neighbors);
            Cell best = from; // 全被挡:原地停留,避免叠进目标格
            int bestDist = int.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Cell c = neighbors[i];
                if (!_bridge.IsCellLoaded(c)) continue;
                if (_bridge.GetBlock(c) == BlockIds.Stone) continue;
                int d = GridMath.Chebyshev(from, c);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = c;
                }
            }
            return best;
        }

        private Cell CellOf(EntityId id)
        {
            if (_bridge.Engine != null && _bridge.Engine.World.Exists(id) &&
                _bridge.Engine.World.Has<SimCore.Components.CompPosition>(id))
                return _bridge.Engine.World.Get<SimCore.Components.CompPosition>(id).Cell;
            return default;
        }

        /// <summary>背包中工具等级最高的物品(采集请求 ToolRef;0 = 徒手)。</summary>
        private ushort FindBestTool()
        {
            if (_bridge.Engine == null) return 0;
            ContentDB content = _bridge.Engine.Content;
            Span<DomainItem.ItemStackView> stacks = stackalloc DomainItem.ItemStackView[DomainItem.ItemCore.MaxSlots];
            int n = _bridge.CopyInventory(stacks);
            ushort best = 0;
            int bestTier = 0;
            for (int i = 0; i < n; i++)
            {
                if (!content.TryGetItem(stacks[i].ItemId, out ItemDto dto)) continue;
                if (dto.ToolTier > bestTier)
                {
                    bestTier = dto.ToolTier;
                    best = stacks[i].ItemId;
                }
            }
            return best;
        }
    }
}
