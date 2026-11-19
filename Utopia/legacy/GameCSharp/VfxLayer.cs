using System;
using System.Collections.Generic;
using GameCore;
using Godot;
using SimCore.Infra;
using DomainItem = SimCore.Domain.ItemCore;

namespace Utopia.Presentation
{
    /// <summary>
    /// 飘字/特效(07 §7.4):C3 事件驱动,对象池上限 200,同屏优先级保底 60FPS。
    /// M0 使用程序绘制(伤害数字/拾取文字/斩击/法球环),零额外素材。
    /// </summary>
    public partial class VfxLayer : Node2D
    {
        private struct FloatText
        {
            public Vector2 Pos;
            public Vector2 Velocity;
            public string Text;
            public Color Color;
            public float Life;
            public float MaxLife;
            public int Size;
        }

        private struct Spark
        {
            public Vector2 Pos;
            public Color Color;
            public float Life;
            public float MaxLife;
            public float Radius;
        }

        private SimViewBridge _bridge = null!;
        private Font? _font;
        private readonly List<FloatText> _texts = new List<FloatText>(64);
        private readonly List<Spark> _sparks = new List<Spark>(64);
        private readonly Random _rng = new Random(20261023);

        public void Initialize(SimViewBridge bridge)
        {
            _bridge = bridge;
            ProcessPriority = 20;
            ZIndex = 20;
            _font = UiStyle.CreateFont();
            bridge.WorldReset += Clear;
        }

        private void Clear()
        {
            _texts.Clear();
            _sparks.Clear();
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (_bridge?.Engine == null || _font == null) return;
            float dt = (float)delta;

            foreach (PresentationEvent ev in _bridge.Events) Consume(ev);

            for (int i = _texts.Count - 1; i >= 0; i--)
            {
                FloatText t = _texts[i];
                t.Life -= dt;
                if (t.Life <= 0f) { _texts.RemoveAt(i); continue; }
                t.Pos += t.Velocity * dt;
                _texts[i] = t;
            }
            for (int i = _sparks.Count - 1; i >= 0; i--)
            {
                Spark s = _sparks[i];
                s.Life -= dt;
                if (s.Life <= 0f) { _sparks.RemoveAt(i); continue; }
                _sparks[i] = s;
            }
            QueueRedraw();
        }

        private void Consume(in PresentationEvent ev)
        {
            switch (ev.Kind)
            {
                case PresentationEventKind.Hit:
                {
                    Vector2 p = CellCenter(ev.X, ev.Y) + new Vector2(0f, -14f);
                    AddText(p, ev.Value.ToString(), ev.Crit ? UiStyle.Warn : Colors.White, ev.Crit ? 20 : 16);
                    AddSpark(p, ev.Crit ? new Color(1f, 0.6f, 0.2f) : new Color(1f, 0.95f, 0.8f), 9f);
                    break;
                }
                case PresentationEventKind.SkillCast:
                {
                    Vector2 p = CellCenter(ev.X, ev.Y);
                    AddSpark(p, new Color(1f, 0.5f, 0.15f), 16f);
                    break;
                }
                case PresentationEventKind.ProjectileHit:
                {
                    AddSpark(CellCenter(ev.X, ev.Y), new Color(1f, 0.62f, 0.2f), 14f);
                    break;
                }
                case PresentationEventKind.Death:
                {
                    AddSpark(CellCenter(ev.X, ev.Y), new Color(0.7f, 0.7f, 0.75f), 18f);
                    break;
                }
                case PresentationEventKind.Gathered:
                {
                    AddSpark(CellCenter(ev.X, ev.Y), new Color(0.5f, 0.95f, 0.5f), 12f);
                    break;
                }
                case PresentationEventKind.ItemTransferred:
                {
                    if (ev.Target.Value != _bridge.PlayerId.Value || ev.Qty <= 0) break;
                    if (!IsVisibleTransfer(ev.Extra)) break;
                    string name = GameText.ItemName(_bridge.Engine?.Content, ev.ItemId);
                    Vector2 p = CellCenter(_bridge.PlayerCell.X, _bridge.PlayerCell.Y)
                                + new Vector2(0f, -28f - (_texts.Count % 5) * 14f);
                    AddText(p, $"+{ev.Qty} {name}", UiStyle.Gold, 15);
                    break;
                }
                case PresentationEventKind.LevelUp:
                {
                    Vector2 p = CellCenter(_bridge.PlayerCell.X, _bridge.PlayerCell.Y) + new Vector2(0f, -44f);
                    AddText(p, $"升级！Lv.{ev.Value}", new Color(0.55f, 1f, 0.75f), 20);
                    AddSpark(p, new Color(0.6f, 1f, 0.8f), 22f);
                    break;
                }
            }
        }

        private static bool IsVisibleTransfer(byte reason)
        {
            return reason == DomainItem.TransferReasons.Pickup
                   || reason == DomainItem.TransferReasons.Gather
                   || reason == DomainItem.TransferReasons.Reward
                   || reason == DomainItem.TransferReasons.Craft
                   || reason == DomainItem.TransferReasons.Trade;
        }

        private static Vector2 CellCenter(int x, int y)
        {
            return new Vector2(PresentationMath.CellCenterPixel(x), PresentationMath.CellCenterPixel(y));
        }

        private void AddText(Vector2 pos, string text, Color color, int size)
        {
            if (_texts.Count >= 200) _texts.RemoveAt(0);
            float drift = (float)(_rng.NextDouble() * 10.0 - 5.0);
            _texts.Add(new FloatText
            {
                Pos = pos,
                Velocity = new Vector2(drift, -26f),
                Text = text,
                Color = color,
                Life = 0.9f,
                MaxLife = 0.9f,
                Size = size,
            });
        }

        private void AddSpark(Vector2 pos, Color color, float radius)
        {
            if (_sparks.Count >= 200) _sparks.RemoveAt(0);
            _sparks.Add(new Spark { Pos = pos, Color = color, Life = 0.35f, MaxLife = 0.35f, Radius = radius });
        }

        public override void _Draw()
        {
            if (_font == null) return;
            for (int i = 0; i < _sparks.Count; i++)
            {
                Spark s = _sparks[i];
                float t = 1f - s.Life / s.MaxLife;
                float r = s.Radius * (0.35f + t * 1.2f);
                float a = Math.Max(0f, s.Life / s.MaxLife);
                var c = new Color(s.Color.R, s.Color.G, s.Color.B, a * 0.9f);
                DrawArc(s.Pos, r, 0f, Mathf.Tau, 18, c, 2f);
                for (int k = 0; k < 4; k++)
                {
                    float ang = k * Mathf.Pi * 0.5f + t;
                    Vector2 d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    DrawLine(s.Pos + d * r * 0.4f, s.Pos + d * r * 1.05f, c, 1.5f);
                }
            }

            for (int i = 0; i < _texts.Count; i++)
            {
                FloatText t = _texts[i];
                float a = Math.Min(1f, t.Life / (t.MaxLife * 0.35f));
                var shadow = new Color(0f, 0f, 0f, a * 0.8f);
                var color = new Color(t.Color.R, t.Color.G, t.Color.B, a);
                Vector2 pos = new Vector2(t.Pos.X - 40f, t.Pos.Y + 1.5f);
                DrawString(_font, pos, t.Text, HorizontalAlignment.Center, 80f, t.Size, shadow);
                DrawString(_font, t.Pos + new Vector2(-40f, 0f), t.Text, HorizontalAlignment.Center, 80f, t.Size, color);
            }
        }
    }
}
