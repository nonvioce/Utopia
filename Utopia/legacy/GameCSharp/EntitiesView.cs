using System;
using System.Collections.Generic;
using GameCore;
using Godot;
using SimCore.Infra;

namespace Utopia.Presentation
{
    /// <summary>
    /// 实体视图(07 §7.1 EntitiesView):按 C2 快照脏/全量同步、双缓冲插值、四方向动画。
    /// M0 素材:玩家 = 骑士剑士(48px 帧),怪物 = 哥布林(32px 帧)。
    /// 角色素材行约定(两套素材一致):0/1/2 = 下/侧/上待机,3/4/5 = 下/侧/上行走,
    /// 6/7/8 = 攻击,9 = 死亡。
    /// </summary>
    public partial class EntitiesView : Node2D
    {
        private SimViewBridge _bridge = null!;
        private Texture2D? _playerSheet;
        private Texture2D? _goblinSheet;
        private readonly Dictionary<uint, EntityView> _views = new Dictionary<uint, EntityView>();

        public void Initialize(SimViewBridge bridge)
        {
            _bridge = bridge;
            ProcessPriority = 0;
            YSortEnabled = true;
            _playerSheet = GD.Load<Texture2D>("res://assets/characters/swordman.png");
            _goblinSheet = GD.Load<Texture2D>("res://assets/characters/goblin.png");
            bridge.WorldReset += ClearAll;
        }

        private void ClearAll()
        {
            foreach (EntityView view in _views.Values)
                view.QueueFree();
            _views.Clear();
        }

        public override void _Process(double delta)
        {
            if (_bridge?.Engine == null) return;
            float dt = (float)delta;

            // 1. C3:受击/施法/死亡 → 动画
            foreach (PresentationEvent ev in _bridge.Events)
            {
                switch (ev.Kind)
                {
                    case PresentationEventKind.Hit:
                        if (_views.TryGetValue(ev.Source.Value, out EntityView? attacker)) attacker.PlayAttack();
                        if (_views.TryGetValue(ev.Target.Value, out EntityView? hit)) hit.Flash();
                        break;
                    case PresentationEventKind.SkillCast:
                        if (_views.TryGetValue(ev.Source.Value, out EntityView? caster)) caster.PlayAttack();
                        break;
                    case PresentationEventKind.Death:
                        if (_views.TryGetValue(ev.Target.Value, out EntityView? dead)) dead.PlayDeath();
                        break;
                }
            }

            // 2. C2:同步快照
            SnapshotFrame cur = _bridge.Current;
            SnapshotFrame prev = _bridge.Previous;
            int playerId = _bridge.PlayerIdInt;
            for (int i = 0; i < cur.Count; i++)
            {
                uint id = (uint)cur.Ids[i];
                if (id == 0) continue;

                int pi = prev.IndexOf(cur.Ids[i]);
                if (pi < 0) pi = i;
                int px = pi < prev.Count ? prev.Pos[pi * 2] : cur.Pos[i * 2];
                int py = pi < prev.Count ? prev.Pos[pi * 2 + 1] : cur.Pos[i * 2 + 1];
                int cx = cur.Pos[i * 2];
                int cy = cur.Pos[i * 2 + 1];
                int flags = cur.Flags[i];
                float hpRaw = cur.HpMp[i * 2];
                float hpPct = 1f;
                if (_bridge.Engine.Entities.IsAlive(new EntityId(id)))
                {
                    int max = _bridge.Engine.Entities.GetMaxHp(new EntityId(id)).Raw;
                    if (max > 0) hpPct = Math.Clamp(hpRaw / max, 0f, 1f);
                }

                bool tamed = _bridge.IsTamed(new EntityId(id));
                if (!_views.TryGetValue(id, out EntityView? view))
                {
                    bool isPlayer = cur.Ids[i] == playerId;
                    view = new EntityView();
                    AddChild(view);
                    view.Setup(isPlayer, isPlayer ? _playerSheet : _goblinSheet, cur.StatHash[i], tamed);
                    _views.Add(id, view);
                }

                var facing = PresentationMath.FacingFromDir8(flags & 7);
                var (wx, wy) = PresentationMath.InterpolateEntity(px, py, cx, cy, _bridge.Alpha);
                view.Sync(dt, new Vector2(wx, wy), facing, px != cx || py != cy,
                    hpPct, cur.StatHash[i], cur.Ids[i] == playerId, tamed);
            }

            // 3. 快照中消失的实体:死亡滞留(死亡动画播完再释放)。
            var stale = new List<uint>();
            foreach (KeyValuePair<uint, EntityView> kv in _views)
            {
                if (cur.IndexOf((int)kv.Key) >= 0) continue;
                kv.Value.BeginLinger(dt);
                if (kv.Value.LingerDone) stale.Add(kv.Key);
            }
            for (int i = 0; i < stale.Count; i++)
            {
                _views[stale[i]].QueueFree();
                _views.Remove(stale[i]);
            }
        }
    }

    /// <summary>单个实体视图:精灵 + 血条 + 受击/攻击/死亡表现。</summary>
    public partial class EntityView : Node2D
    {
        private Sprite2D _sprite = null!;
        private bool _isPlayer;
        private bool _tamed;
        private float _spriteOffsetY;

        private float _animClock;
        private float _moveHold;
        private float _attackTimer;
        private float _flashTimer;
        private float _lingerTimer;
        private float _deathTimer;
        private bool _dying;
        private bool _lingering;
        private int _lastStatHash;
        private float _hpPct = 1f;
        private FacingView _facing = new FacingView(Facing4.Down, false);
        private bool _moving;

        /// <summary>
        /// 滞留计时完毕。必须用“开始滞留 + 计时归零或为负”判定:
        /// 帧步长几乎不会让计时器恰好等于 0,旧的“恰好等于 0”判定永远不成立,
        /// 尸体就会反复进入 BeginLinger 首帧并重播死亡动画(死亡动画循环 bug)。
        /// </summary>
        public bool LingerDone => _lingering && _lingerTimer <= 0f;

        public void Setup(bool isPlayer, Texture2D? sheet, int statHash, bool tamed)
        {
            _isPlayer = isPlayer;
            _tamed = tamed;
            _spriteOffsetY = isPlayer ? -10f : -2f;
            _lastStatHash = statHash;

            _sprite = new Sprite2D
            {
                Texture = sheet,
                Hframes = 6,
                Vframes = 13,
                Centered = true,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                Position = new Vector2(0f, _spriteOffsetY),
            };
            AddChild(_sprite);
            ZIndex = 0;
        }

        public void PlayAttack() => _attackTimer = 0.42f;
        public void Flash() => _flashTimer = 0.12f;

        public void PlayDeath()
        {
            _dying = true;
            _deathTimer = 0f;
        }

        /// <summary>实体已从快照消失:继续播放死亡动画并淡出(1.1 秒)。</summary>
        public void BeginLinger(float dt)
        {
            if (!_lingering)
            {
                _lingering = true;
                _dying = true;
                _deathTimer = 0f;
                _lingerTimer = 1.1f;
            }
            else _lingerTimer -= dt;

            _deathTimer += dt;
            _sprite.Frame = 9 * 6 + Math.Min(3, (int)(_deathTimer * 8f));
            float alpha = _deathTimer < 0.5f ? 1f : Math.Max(0f, 1f - (_deathTimer - 0.5f) * 1.8f);
            Modulate = new Color(1f, 1f, 1f, alpha);
            Visible = alpha > 0.02f;
        }

        public void Sync(float dt, Vector2 worldPos, FacingView facing, bool moved,
            float hpPct, int statHash, bool isPlayer, bool tamed)
        {
            Position = worldPos;
            _facing = facing;
            _tamed = tamed;
            _hpPct = hpPct;
            _lastStatHash = statHash;
            _animClock += dt;
            if (moved) _moveHold = 0.22f;
            else if (_moveHold > 0f) _moveHold -= dt;
            _moving = _moveHold > 0f;
            if (_attackTimer > 0f) _attackTimer -= dt;
            if (_flashTimer > 0f) _flashTimer -= dt;
            if (_dying) _deathTimer += dt;

            int rowGroup = PresentationMath.FacingRowGroup(facing.Facing);
            int row;
            int frame;
            if (_dying)
            {
                row = 9;
                frame = Math.Min(3, (int)(_deathTimer * 8f));
            }
            else if (_attackTimer > 0f)
            {
                row = 6 + rowGroup;
                frame = Math.Min(5, (int)((0.42f - _attackTimer) * 16f));
            }
            else if (_moving)
            {
                row = 3 + rowGroup;
                frame = (int)(_animClock * 9f) % 6;
            }
            else
            {
                row = rowGroup;
                frame = (int)(_animClock * 3f) % 4;
            }

            _sprite.Frame = row * 6 + frame;
            _sprite.FlipH = _facing.Facing == Facing4.Left;
            _sprite.Modulate = _flashTimer > 0f ? new Color(1.7f, 1.3f, 1.3f) : Colors.White;

            if (_lingering && _deathTimer > 0.6f)
                Modulate = new Color(1f, 1f, 1f, Math.Max(0f, 1f - (_deathTimer - 0.6f) * 1.6f));
            else if (!_dying) Modulate = Colors.White;

            QueueRedraw();
            Visible = true;
            if (!isPlayer && _dying && _deathTimer > 1.4f) Visible = false;
        }

        public override void _Draw()
        {
            if (_isPlayer) return; // 玩家血条由 HUD 展示
            float barY = _spriteOffsetY - (_isPlayer ? 34f : 22f);
            const float width = 22f;
            const float height = 3f;
            var bg = new Rect2(-width * 0.5f, barY, width, height);
            DrawRect(bg, new Color(0.08f, 0.06f, 0.1f, 0.9f));
            var inner = new Rect2(-width * 0.5f + 1f, barY + 1f, (width - 2f) * _hpPct, height - 2f);
            DrawRect(inner, new Color(0.85f, 0.2f, 0.22f));

            // M1:已驯服标记(绿色小菱形)
            if (_tamed)
            {
                float ty = _spriteOffsetY - 30f;
                DrawColoredPolygon(new[]
                {
                    new Vector2(0f, ty), new Vector2(4f, ty + 4f),
                    new Vector2(0f, ty + 8f), new Vector2(-4f, ty + 4f),
                }, new Color(0.45f, 0.9f, 0.45f));
            }
        }
    }
}
