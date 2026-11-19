using System;
using System.Collections.Generic;
using GameCore;
using Godot;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using DomainItem = SimCore.Domain.ItemCore;

namespace Utopia.Presentation
{
    /// <summary>
    /// HUD(07 §7.7):血蓝条、时钟、技能槽、背包、悬停信息、toast、死亡提示。
    /// 只读 C2/C4 数据 + 表现状态;游戏结果永远等模拟层事件回传(禁止乐观更新)。
    /// </summary>
    public partial class Hud : Control
    {
        private struct ToastEntry
        {
            public string Text;
            public float Life;
        }

        private SimViewBridge _bridge = null!;
        private Font? _font;
        private bool _inventoryOpen;
        private bool _craftOpen;
        private readonly List<ToastEntry> _toasts = new List<ToastEntry>(6);

        private readonly DomainItem.ItemStackView[] _stacks = new DomainItem.ItemStackView[DomainItem.ItemCore.MaxSlots];
        private int _stackCount;

        private readonly List<ItemHit> _itemHits = new List<ItemHit>(64);
        private readonly List<ItemHit> _equipHits = new List<ItemHit>(4);
        private readonly List<RecipeHit> _recipeHits = new List<RecipeHit>(32);

        private readonly struct ItemHit
        {
            public readonly Rect2 Rect;
            public readonly ushort ItemId;
            public readonly int Count;
            public readonly byte EquipSlot;
            public ItemHit(Rect2 rect, ushort itemId, int count, byte equipSlot = 0)
            {
                Rect = rect; ItemId = itemId; Count = count; EquipSlot = equipSlot;
            }
        }

        private readonly struct RecipeHit
        {
            public readonly Rect2 Rect;
            public readonly ushort RecipeRef;
            public readonly bool CanCraft;
            public RecipeHit(Rect2 rect, ushort recipeRef, bool canCraft)
            {
                Rect = rect; RecipeRef = recipeRef; CanCraft = canCraft;
            }
        }

        public void Initialize(SimViewBridge bridge)
        {
            _bridge = bridge;
            ProcessPriority = 30;
            _font = UiStyle.CreateFont();
            MouseFilter = MouseFilterEnum.Ignore;
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            bridge.Toast += Toast;
            bridge.WorldReset += () => { _inventoryOpen = false; _toasts.Clear(); };
        }

        public void ToggleInventory()
        {
            _inventoryOpen = !_inventoryOpen;
            if (_inventoryOpen) _craftOpen = false;
        }

        public void ToggleCraft()
        {
            _craftOpen = !_craftOpen;
            if (_craftOpen) _inventoryOpen = false;
        }

        public void ClosePanels()
        {
            _inventoryOpen = false;
            _craftOpen = false;
        }

        public bool HasPanelOpen => _inventoryOpen || _craftOpen;

        public void Toast(string text)
        {
            _toasts.Add(new ToastEntry { Text = text, Life = 3.2f });
            if (_toasts.Count > 5) _toasts.RemoveAt(0);
        }

        public override void _Process(double delta)
        {
            QueueRedraw();
            if (_bridge.Engine == null) return;
            for (int i = _toasts.Count - 1; i >= 0; i--)
            {
                ToastEntry t = _toasts[i];
                t.Life -= (float)delta;
                if (t.Life <= 0f) _toasts.RemoveAt(i);
                else _toasts[i] = t;
            }
            _stackCount = _bridge.CopyInventory(_stacks);
            MouseFilter = HasPanelOpen ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        }

        /// <summary>面板鼠标交互(M1):背包点击使用/装备,右键丢弃;装备槽点击卸下;合成点击制作。</summary>
        public override void _GuiInput(InputEvent @event)
        {
            if (@event is not InputEventMouseButton mb || !mb.Pressed) return;
            Vector2 pos = mb.Position;

            if (_inventoryOpen)
            {
                for (int i = 0; i < _itemHits.Count; i++)
                {
                    ItemHit hit = _itemHits[i];
                    if (!hit.Rect.HasPoint(pos)) continue;
                    if (mb.ButtonIndex == MouseButton.Left) _bridge.Use(hit.ItemId);
                    else if (mb.ButtonIndex == MouseButton.Right) _bridge.Drop(hit.ItemId, 1);
                    AcceptEvent();
                    return;
                }
                for (int i = 0; i < _equipHits.Count; i++)
                {
                    ItemHit hit = _equipHits[i];
                    if (!hit.Rect.HasPoint(pos)) continue;
                    if (mb.ButtonIndex == MouseButton.Left) _bridge.Unequip(hit.EquipSlot);
                    AcceptEvent();
                    return;
                }
            }
            else if (_craftOpen)
            {
                for (int i = 0; i < _recipeHits.Count; i++)
                {
                    RecipeHit hit = _recipeHits[i];
                    if (!hit.Rect.HasPoint(pos)) continue;
                    if (mb.ButtonIndex == MouseButton.Left)
                    {
                        if (hit.CanCraft) _bridge.Craft(hit.RecipeRef);
                        else Toast("材料/知识/工作站不足");
                    }
                    AcceptEvent();
                    return;
                }
            }
        }

        public override void _Draw()
        {
            if (_font == null) return;
            Vector2 vp = Size;
            if (_bridge.FatalError != null)
            {
                DrawFatal(vp);
                return;
            }
            if (_bridge.Engine == null) return;

            DrawVitals();
            DrawClock(vp);
            DrawSkills(vp);
            DrawInventorySummary(vp);
            DrawHoverInfo(vp);
            DrawHints(vp);
            DrawToasts(vp);
            if (_inventoryOpen) DrawInventoryPanel(vp);
            if (_craftOpen) DrawCraftPanel(vp);
            if (!_bridge.PlayerAlive) DrawDeath(vp);
        }

        // ==================== 面板绘制 ====================

        private void DrawVitals()
        {
            var panel = new Rect2(12f, 12f, 300f, 136f);
            Panel(panel);

            EntityId p = _bridge.PlayerId;
            float hpRaw = 0f, mpRaw = 0f;
            int hpMax = 1, mpMax = 1;
            SnapshotFrame cur = _bridge.Current;
            int idx = cur.IndexOf(_bridge.PlayerIdInt);
            if (idx >= 0)
            {
                hpRaw = cur.HpMp[idx * 2] / (float)Fp32.OneRaw;
                mpRaw = cur.HpMp[idx * 2 + 1] / (float)Fp32.OneRaw;
            }
            if (_bridge.Engine!.Entities.IsAlive(p))
            {
                hpMax = Math.Max(1, _bridge.Engine.Entities.GetMaxHp(p).Raw);
                mpMax = Math.Max(1, _bridge.Engine.Entities.GetStat(p, StatKey.MaxMp).Raw);
            }
            float hpMaxF = hpMax / (float)Fp32.OneRaw;
            float mpMaxF = mpMax / (float)Fp32.OneRaw;

            Text(new Vector2(22f, 16f), "冒险者", 16, UiStyle.Text);
            Text(new Vector2(112f, 19f), $"第 {Calendar.DayOfTick(_bridge.TickCount) + 1} 天 · {GameText.PhaseName((int)Calendar.PhaseOfTick(_bridge.TickCount))}", 12, UiStyle.TextDim);

            Bar(new Rect2(22f, 38f, 262f, 14f), hpRaw / hpMaxF, UiStyle.Hp);
            Text(new Vector2(26f, 38f), $"HP {Mathf.RoundToInt(hpRaw)} / {Mathf.RoundToInt(hpMaxF)}", 11, Colors.White);
            Bar(new Rect2(22f, 56f, 262f, 11f), mpRaw / mpMaxF, UiStyle.Mp);
            Text(new Vector2(26f, 56f), $"MP {Mathf.RoundToInt(mpRaw)} / {Mathf.RoundToInt(mpMaxF)}", 10, Colors.White);

            // M1 生存四要素:饥饿/口渴/体温/疾病
            SimViewBridge.NeedsView needs = _bridge.PlayerNeeds;
            Bar(new Rect2(22f, 74f, 126f, 9f), needs.Hunger, UiStyle.NeedHunger);
            Text(new Vector2(24f, 72f), $"饥饿 {Mathf.RoundToInt(needs.Hunger * 100)}%", 10, Colors.White);
            Bar(new Rect2(158f, 74f, 126f, 9f), needs.Thirst, UiStyle.NeedThirst);
            Text(new Vector2(160f, 72f), $"口渴 {Mathf.RoundToInt(needs.Thirst * 100)}%", 10, Colors.White);

            string tempText = $"体温 {needs.BodyTempC:0}℃ · 环境 {_bridge.PlayerAmbientTemp:0}℃";
            Text(new Vector2(22f, 88f), tempText, 11, needs.BodyTempC < 5f || needs.BodyTempC > 34f ? UiStyle.Warn : UiStyle.TextDim);
            if (_bridge.PlayerSick)
                Text(new Vector2(200f, 88f), "发热!", 12, UiStyle.Warn);

            ushort gold = GoldItemId();
            Text(new Vector2(22f, 106f), $"金币 {_bridge.CountItem(gold)}", 12, UiStyle.Gold);
            Text(new Vector2(120f, 106f), $"怪物 {MonsterCount()}", 12, UiStyle.TextDim);
            Text(new Vector2(205f, 106f), $"{_bridge.SeasonName}季 · {_bridge.WeatherName}", 12, UiStyle.TextDim);
        }

        private void DrawClock(Vector2 vp)
        {
            int tickOfDay = Calendar.TickOfDay(_bridge.TickCount);
            int minutes = (int)(tickOfDay / (double)SimClock.TicksPerDay * 24 * 60);
            int hour = minutes / 60;
            int minute = minutes % 60;
            string phase = GameText.PhaseName((int)Calendar.PhaseOfTick(_bridge.TickCount));
            var panel = new Rect2(vp.X - 276f, 12f, 264f, 110f);
            Panel(panel);
            Text(new Vector2(vp.X - 264f, 18f), $"{hour:00}:{minute:00}  {phase}", 16, UiStyle.Text);
            Text(new Vector2(vp.X - 264f, 40f), $"{_bridge.SeasonName}季 · {_bridge.WeatherName} · tick {_bridge.TickCount}", 12, UiStyle.TextDim);
            Text(new Vector2(vp.X - 264f, 56f), $"命中 {_bridge.HitCount} · 击杀 {_bridge.KillCount} · 采集 {_bridge.GatherCount}", 11, UiStyle.TextDim);
            Text(new Vector2(vp.X - 264f, 72f), $"存档:Ctrl+S / F5 手动 · 每 10 分钟自动(槽 2)", 11, UiStyle.TextDim);
            Text(new Vector2(vp.X - 264f, 88f), $"FPS {Godot.Engine.GetFramesPerSecond()}", 11, UiStyle.TextDim);
        }

        private void DrawSkills(Vector2 vp)
        {
            const float box = 54f;
            const float gap = 8f;
            int count = SkillCount();
            float total = count * box + Math.Max(0, count - 1) * gap;
            float x = vp.X * 0.5f - total * 0.5f;
            float y = vp.Y - 92f;

            string[] keys = { "Q", "E", "R", "F" };
            for (int i = 0; i < count; i++)
            {
                var r = new Rect2(x + i * (box + gap), y, box, box);
                Panel(r);
                ushort skillRef = SkillRef(i);
                string name = GameText.SkillName(_bridge.Engine!.Content, skillRef);
                float cd = CooldownSeconds(i);
                Color c = cd > 0f ? UiStyle.TextDim : UiStyle.Text;
                Text(new Vector2(r.Position.X + 6f, r.Position.Y + 6f), keys[Math.Min(i, keys.Length - 1)], 15, UiStyle.Gold);
                Text(new Vector2(r.Position.X + 6f, r.Position.Y + 26f), name, 12, c);
                if (cd > 0f)
                {
                    var overlay = new Rect2(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y * Math.Min(1f, cd / 2f));
                    DrawRect(overlay, new Color(0f, 0f, 0f, 0.45f));
                    Text(new Vector2(r.Position.X + 6f, r.Position.Y + 40f), $"{cd:0.0}s", 11, UiStyle.Warn);
                }
            }
        }

        private void DrawInventorySummary(Vector2 vp)
        {
            var panel = new Rect2(12f, vp.Y - 132f, 300f, 120f);
            Panel(panel);
            Text(new Vector2(22f, panel.Position.Y + 6f), "背包(Tab 展开)", 14, UiStyle.Gold);
            int shown = Math.Min(_stackCount, 6);
            for (int i = 0; i < shown; i++)
            {
                DomainItem.ItemStackView s = _stacks[i];
                string name = GameText.ItemName(_bridge.Engine!.Content, s.ItemId);
                Text(new Vector2(24f, panel.Position.Y + 26f + i * 14f), $"[{i + 1}] {name} ×{s.Count}", 12, UiStyle.Text);
            }
            if (_stackCount == 0)
                Text(new Vector2(24f, panel.Position.Y + 30f), "(空)", 12, UiStyle.TextDim);
        }

        private void DrawHoverInfo(Vector2 vp)
        {
            // HUD 在 CanvasLayer 下:屏幕坐标 → 世界坐标要用视口默认画布变换(含相机)。
            Vector2 screen = GetViewport().GetMousePosition();
            Vector2 world = GetViewport().GetCanvasTransform().AffineInverse() * screen;
            var cell = new Cell(PresentationMath.PixelToCell(world.X), PresentationMath.PixelToCell(world.Y));
            if (!_bridge.IsCellLoaded(cell)) return;

            ushort block = _bridge.GetBlock(cell);
            string terrain = GameText.TerrainName(block);
            string extra = "";
            int entity = EntityAt(cell);
            if (entity != 0)
            {
                var id = new EntityId((uint)entity);
                ushort race = _bridge.Engine!.Entities.RaceOf(id);
                extra = GameText.RaceName(_bridge.Engine.Content, race);
                int pct = (int)(_bridge.Engine.Entities.HpPct(id).Raw * 100L / Fp32.OneRaw);
                extra += $" {pct}%";
                if (_bridge.IsTamed(id)) extra += " · 伙伴";
                else extra += " · 右键抓捕";
            }
            else if (_bridge.IsGatherableBlock(block))
            {
                extra = block switch
                {
                    3 => "右键采集(浆果)",
                    4 => "右键采集(需石镐)",
                    8 => "右键采集(木材)",
                    9 => "右键采集(泉水)",
                    _ => "右键采集",
                };
            }
            else if (_bridge.TryGetOverride(cell, out ushort over))
            {
                extra = over == WorldView.WoodBlockId ? "玩家铺设" : "已改造";
            }

            Cell pc = _bridge.PlayerCell;
            int dist = Math.Max(Math.Abs(cell.X - pc.X), Math.Abs(cell.Y - pc.Y));
            string line = $"{cell.X},{cell.Y} · {terrain}" + (extra.Length > 0 ? $" · {extra}" : "") + $" · 距离 {dist}";

            float w = 20f + line.Length * 13f;
            var r = new Rect2(screen.X + 18f, screen.Y + 14f, Math.Min(460f, w), 24f);
            DrawRect(r, UiStyle.PanelBgSoft);
            DrawRect(r, new Color(1f, 1f, 1f, 0.18f), false, 1f);
            Text(new Vector2(r.Position.X + 8f, r.Position.Y + 4f), line, 12, UiStyle.Text);
        }

        private void DrawHints(Vector2 vp)
        {
            string hint = _inventoryOpen
                ? "左键使用/装备 · 右键丢弃 1 件 · 装备槽左键卸下 · Tab 收起"
                : _craftOpen
                    ? "左键制作(材料/知识/工作站需满足) · C 收起"
                    : "WASD 移动 · 左键攻击 · 右键移动/采集/抓捕 · QERF 技能 · 1-5 使用 · Tab 背包 · C 合成 · B 建造 · Z 换方块 · X 挖掘 · Ctrl+S 存 / Ctrl+L 读 / F5/F9/F8";
            var r = new Rect2(vp.X * 0.5f - 380f, vp.Y - 26f, 900f, 20f);
            DrawRect(r, new Color(0f, 0f, 0f, 0.35f));
            Text(new Vector2(r.Position.X + 10f, r.Position.Y + 2f), hint, 12, UiStyle.TextDim);
        }

        private void DrawToasts(Vector2 vp)
        {
            float y = 100f;
            for (int i = 0; i < _toasts.Count; i++)
            {
                ToastEntry t = _toasts[i];
                float a = Math.Min(1f, t.Life / 0.5f);
                float textW = _font!.GetStringSize(t.Text, HorizontalAlignment.Left, -1f, 14).X;
                float w = Math.Min(vp.X - 40f, textW + 28f);
                var r = new Rect2(vp.X * 0.5f - w * 0.5f, y, w, 26f);
                DrawRect(r, new Color(0.05f, 0.04f, 0.07f, 0.82f * a));
                DrawRect(r, new Color(UiStyle.Border.R, UiStyle.Border.G, UiStyle.Border.B, 0.6f * a), false, 1f);
                Text(new Vector2(r.Position.X, r.Position.Y + 4f), t.Text, 14, new Color(1f, 1f, 1f, a), HorizontalAlignment.Center, w);
                y += 30f;
            }
        }

        private void DrawInventoryPanel(Vector2 vp)
        {
            _itemHits.Clear();
            _equipHits.Clear();
            var r = new Rect2(vp.X * 0.5f - 360f, vp.Y * 0.5f - 240f, 720f, 480f);
            Panel(r);
            ContentDB content = _bridge.Engine!.Content;
            Text(new Vector2(r.Position.X + 20f, r.Position.Y + 14f), "背包与装备(Tab 收起)", 20, UiStyle.Gold);
            Text(new Vector2(r.Position.X + 20f, r.Position.Y + 44f), $"物品 {_stackCount} 组 · 金币 {_bridge.CountItem(GoldItemId())}", 13, UiStyle.TextDim);
            Text(new Vector2(r.Position.X + 20f, r.Position.Y + 62f), "左键使用/装备 · 右键丢弃 1 件", 12, UiStyle.TextDim);

            int rows = 18;
            float listX = r.Position.X + 20f;
            float listY = r.Position.Y + 88f;
            float listW = 380f;
            float rowH = 19f;
            for (int i = 0; i < _stackCount && i < rows * 2; i++)
            {
                DomainItem.ItemStackView s = _stacks[i];
                int col = i / rows;
                int row = i % rows;
                float x = listX + col * 196f;
                float y = listY + row * rowH;
                var hitRect = new Rect2(x - 2f, y - 2f, listW * 0.48f, rowH);
                _itemHits.Add(new ItemHit(hitRect, s.ItemId, s.Count));

                string cat = "·";
                if (content.TryGetItem(s.ItemId, out ItemDto dto))
                {
                    cat = dto.MainCategory switch
                    {
                        ItemCategory.Equipment => "装",
                        ItemCategory.Tool => "具",
                        ItemCategory.Placeable => "放",
                        _ when dto.KnowledgeReq != 0 => "书",
                        _ => "材",
                    };
                }
                Text(new Vector2(x, y), $"[{cat}] {GameText.ItemName(content, s.ItemId)}", 13, UiStyle.Text);
                Text(new Vector2(x + 150f, y), $"×{s.Count}", 13, UiStyle.Gold);
            }
            if (_stackCount == 0)
                Text(new Vector2(listX, listY), "(空背包)", 15, UiStyle.TextDim);

            // 装备槽与属性
            float ex = r.Position.X + 430f;
            float ey = r.Position.Y + 92f;
            Text(new Vector2(ex, ey - 18f), "装备", 15, UiStyle.Gold);
            string[] slotNames = { "武器", "护甲", "饰品" };
            for (byte slot = 1; slot <= 3; slot++)
            {
                ushort item = _bridge.Equipped(slot);
                float y = ey + (slot - 1) * 34f;
                var slotRect = new Rect2(ex, y, 250f, 26f);
                DrawRect(slotRect, new Color(0.12f, 0.1f, 0.14f, 0.9f));
                DrawRect(slotRect, new Color(1f, 1f, 1f, 0.12f), false, 1f);
                string itemName = item != 0 ? GameText.ItemName(content, item) : "空";
                Text(new Vector2(ex + 8f, y + 5f), $"{slotNames[slot - 1]}:{itemName}", 13,
                    item != 0 ? UiStyle.Text : UiStyle.TextDim);
                if (item != 0) _equipHits.Add(new ItemHit(slotRect, item, 1, slot));
            }

            EntityId p = _bridge.PlayerId;
            bool alive = _bridge.Engine.Entities.IsAlive(p);
            float sy = ey + 116f;
            Text(new Vector2(ex, sy), "属性", 15, UiStyle.Gold);
            Text(new Vector2(ex, sy + 22f), $"攻击 {(alive ? _bridge.Engine.Entities.GetStat(p, StatKey.Attack).ToIntRounded() : 0)}", 13, UiStyle.Text);
            Text(new Vector2(ex, sy + 40f), $"护甲 {(alive ? _bridge.Engine.Entities.GetStat(p, StatKey.Armor).ToIntRounded() : 0)}", 13, UiStyle.Text);
            Text(new Vector2(ex, sy + 58f), $"幸运 {(alive ? _bridge.Engine.Entities.GetStat(p, StatKey.Luck).ToIntRounded() : 0)}", 13, UiStyle.Text);
            Text(new Vector2(ex, sy + 76f), $"保暖 {(alive ? _bridge.Engine.Items.WarmthOf(p) : 0)}℃", 13, UiStyle.Text);

            bool smith = _bridge.HasKnowledge("knowledge:smithing");
            Text(new Vector2(ex, sy + 102f), $"锻造知识:{(smith ? "已解锁" : "未解锁")}", 12,
                smith ? UiStyle.Good : UiStyle.TextDim);
        }

        private void DrawCraftPanel(Vector2 vp)
        {
            _recipeHits.Clear();
            var r = new Rect2(vp.X * 0.5f - 350f, vp.Y * 0.5f - 250f, 700f, 500f);
            Panel(r);
            ContentDB content = _bridge.Engine!.Content;
            Text(new Vector2(r.Position.X + 20f, r.Position.Y + 14f), "合成(C 收起)", 20, UiStyle.Gold);
            Text(new Vector2(r.Position.X + 20f, r.Position.Y + 44f), "左键制作 · 带「台」的配方需携带工作站(锻造工具)", 12, UiStyle.TextDim);

            int maxRows = 17;
            int shown = 0;
            for (ushort id = 1; content.TryGetRecipe(id, out RecipeDto recipe); id++)
            {
                if (shown >= maxRows) break;
                bool can = CanCraft(recipe);
                float y = r.Position.Y + 76f + shown * 24f;
                var hitRect = new Rect2(r.Position.X + 16f, y - 2f, r.Size.X - 32f, 23f);
                _recipeHits.Add(new RecipeHit(hitRect, id, can));

                string station = recipe.StationItemId != 0
                    ? $" [台:{GameText.ItemName(content, recipe.StationItemId)}]" : "";
                string name = GameText.RecipeName(content, id);
                Text(new Vector2(r.Position.X + 24f, y), name + station, 13, can ? UiStyle.Text : UiStyle.TextDim);
                Text(new Vector2(r.Position.X + 300f, y), InputsText(content, recipe), 12,
                    can ? UiStyle.Text : UiStyle.TextDim);
                Text(new Vector2(r.Position.X + 570f, y), can ? "可制作" : "缺材料/知识", 12,
                    can ? UiStyle.Good : UiStyle.Warn);
                shown++;
            }
        }

        private bool CanCraft(in RecipeDto recipe)
        {
            EntityId p = _bridge.PlayerId;
            SimCore.World.SimEngine engine = _bridge.Engine!;
            if (recipe.KnowledgeReq != 0 && !engine.Items.HasKnowledge(p, recipe.KnowledgeReq)) return false;
            if (recipe.StationItemId != 0 && engine.Items.Count(p, recipe.StationItemId) == 0) return false;
            for (int i = 0; i < recipe.Inputs.Length; i++)
                if (engine.Items.Count(p, recipe.Inputs[i].ItemId) < recipe.Inputs[i].Count) return false;
            return true;
        }

        private string InputsText(ContentDB content, in RecipeDto recipe)
        {
            string text = "";
            for (int i = 0; i < recipe.Inputs.Length; i++)
            {
                if (i > 0) text += " + ";
                text += $"{GameText.ItemName(content, recipe.Inputs[i].ItemId)}×{recipe.Inputs[i].Count}";
            }
            text += $" → {GameText.ItemName(content, recipe.Output.ItemId)}×{recipe.Output.Count}";
            return text;
        }

        private void DrawDeath(Vector2 vp)
        {
            DrawRect(new Rect2(0f, 0f, vp.X, vp.Y), new Color(0.15f, 0.02f, 0.03f, 0.55f));
            Text(new Vector2(vp.X * 0.5f - 200f, vp.Y * 0.5f - 60f), "你死了", 48, new Color(1f, 0.4f, 0.35f), HorizontalAlignment.Center, 400f);
            Text(new Vector2(vp.X * 0.5f - 200f, vp.Y * 0.5f + 10f), "Enter 重生 · F9 读取存档", 18, UiStyle.Text, HorizontalAlignment.Center, 400f);
        }

        private void DrawFatal(Vector2 vp)
        {
            DrawRect(new Rect2(0f, 0f, vp.X, vp.Y), new Color(0f, 0f, 0f, 0.8f));
            Text(new Vector2(60f, 80f), "SimCore 启动失败", 26, UiStyle.Warn);
            Text(new Vector2(60f, 130f), _bridge.FatalError ?? "", 14, UiStyle.Text);
        }

        // ==================== 绘制辅助 ====================

        private void Panel(Rect2 r)
        {
            DrawRect(r, UiStyle.PanelBg);
            DrawRect(r, UiStyle.Border, false, 1f);
            DrawRect(new Rect2(r.Position.X + 2f, r.Position.Y + 2f, r.Size.X - 4f, 1f), new Color(1f, 1f, 1f, 0.05f));
        }

        private void Bar(Rect2 r, float pct, Color color)
        {
            pct = Math.Clamp(pct, 0f, 1f);
            DrawRect(r, new Color(0.05f, 0.04f, 0.06f, 1f));
            DrawRect(new Rect2(r.Position.X + 1f, r.Position.Y + 1f, (r.Size.X - 2f) * pct, r.Size.Y - 2f), color);
            DrawRect(r, new Color(0f, 0f, 0f, 0.6f), false, 1f);
        }

        private void Text(Vector2 pos, string text, int size, Color color,
            HorizontalAlignment align = HorizontalAlignment.Left, float width = -1f)
        {
            DrawString(_font!, pos + new Vector2(0f, size * 0.82f), text, align, width, size, color);
        }

        // ==================== 数据辅助 ====================

        private ushort GoldItemId() => _bridge.Engine?.Content.ItemIdOf("item:gold") ?? (ushort)0;

        private int MonsterCount()
        {
            SnapshotFrame cur = _bridge.Current;
            int n = 0;
            for (int i = 0; i < cur.Count; i++)
                if (cur.Ids[i] != _bridge.PlayerIdInt) n++;
            return n;
        }

        private int EntityAt(Cell cell)
        {
            SnapshotFrame cur = _bridge.Current;
            for (int i = 0; i < cur.Count; i++)
            {
                if (cur.Ids[i] == _bridge.PlayerIdInt) continue;
                if (cur.Pos[i * 2] == cell.X && cur.Pos[i * 2 + 1] == cell.Y) return cur.Ids[i];
            }
            return 0;
        }

        private int SkillCount()
        {
            if (_bridge.Engine == null) return 0;
            EntityId p = _bridge.PlayerId;
            if (!_bridge.Engine.World.Has<CompSkills>(p)) return 0;
            return Math.Min(4, (int)_bridge.Engine.World.Get<CompSkills>(p).Count);
        }

        private ushort SkillRef(int slot)
        {
            if (_bridge.Engine == null) return 0;
            EntityId p = _bridge.PlayerId;
            if (!_bridge.Engine.World.Has<CompSkills>(p)) return 0;
            ref CompSkills skills = ref _bridge.Engine.World.Get<CompSkills>(p);
            return slot < skills.Count ? skills.Slots[slot].SkillRef : (ushort)0;
        }

        private float CooldownSeconds(int slot)
        {
            if (_bridge.Engine == null) return 0f;
            EntityId p = _bridge.PlayerId;
            if (!_bridge.Engine.World.Has<CompSkills>(p)) return 0f;
            ref CompSkills skills = ref _bridge.Engine.World.Get<CompSkills>(p);
            if (slot >= skills.Count) return 0f;
            ulong ready = skills.Slots[slot].ReadyTick;
            ulong now = _bridge.TickCount;
            return ready <= now ? 0f : (ready - now) / (float)SimClock.TicksPerSecond;
        }
    }
}
