using System;
using Funfun.Game.Assets;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 世界层短命特效池：收获像素粒子、数量飘字与建造/拆除烟尘。
/// 固定容量、零节点分配；由 WorldRoot 每帧推进，受 UiMotion.ReducedMotion 门控。
/// 只画表现，不读 ECS、不写模拟状态、不重算任何规则数值。
/// </summary>
public partial class WorldFxLayer : Node2D
{
    public const int MaxParticles = 128;
    public const int HarvestMinParticles = 4;
    public const int HarvestMaxParticles = 6;
    public const float HarvestParticleLife = 0.55f;
    public const float HarvestFloatLife = 0.75f;
    public const float DustLife = 0.24f;
    public const int FloatFontSize = 16;

    private const float FloatRise = 42f;
    private const float FloatHalfWidth = 120f;
    private const int DustPuffs = 5;

    private static readonly Color GoldColor = new(1f, 0.68f, 0.2f);
    private static readonly Color PaleGoldColor = new(1f, 0.957f, 0.722f);
    private static readonly Color InkColor = new(0.247f, 0.157f, 0.196f);
    private static readonly Color DustColor = new(0.85f, 0.78f, 0.66f, 0.62f);

    private struct Particle
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Age;
        public float Life;
        public float Size;
        public float Growth;
        public float Gravity;
        public Color Color;
        public bool IsDust;
    }

    private readonly Particle[] _particles = new Particle[MaxParticles];
    private int _particleCount;
    private string _floatText = string.Empty;
    private Vector2 _floatOrigin;
    private float _floatAge;
    private float _floatLife;
    private bool _floatActive;

    public int ActiveParticleCount => _particleCount;

    public int ActiveHarvestParticleCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _particleCount; i++)
            {
                if (!_particles[i].IsDust)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public int ActiveDustParticleCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _particleCount; i++)
            {
                if (_particles[i].IsDust)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public string ActiveFloatText => _floatActive ? _floatText : string.Empty;

    public bool FloatTextVisible => _floatActive;

    /// <summary>收获特效：格中心 4–6 粒像素粒子 + 「+N」数量飘字。</summary>
    public bool SpawnHarvest(Vector2 cellCenter, int units, int plotId)
    {
        if (UiMotion.ReducedMotion)
        {
            return false;
        }

        int count = HarvestMinParticles
            + Mathf.PosMod(units + plotId, HarvestMaxParticles - HarvestMinParticles + 1);
        for (int i = 0; i < count; i++)
        {
            int seed = i + plotId * 3;
            float dir = (i % 2 == 0 ? -1f : 1f) * (28f + 16f * Mathf.PosMod(seed, 3));
            float vy = -(150f + 20f * Mathf.PosMod(seed * 7, 4));
            var particle = new Particle
            {
                Position = cellCenter + new Vector2(
                    Mathf.PosMod(seed * 5, 9) - 4f,
                    Mathf.PosMod(seed * 3, 7) - 5f),
                Velocity = new Vector2(dir, vy),
                Age = 0f,
                Life = HarvestParticleLife,
                Size = 6f,
                Growth = 0f,
                Gravity = 460f,
                Color = i % 3 == 2 ? GoldColor : PaleGoldColor,
                IsDust = false,
            };
            AddParticle(particle);
        }

        _floatText = "+" + Mathf.Max(0, units);
        _floatOrigin = cellCenter + new Vector2(0f, -14f);
        _floatAge = 0f;
        _floatLife = HarvestFloatLife;
        _floatActive = true;
        QueueRedraw();
        return true;
    }

    /// <summary>建造/拆除落地烟尘：沿占地底边铺开 5 团短烟尘，0.24s 内扩散淡出。</summary>
    public bool SpawnDust(Vector2 groundCenter, float footprintWidth)
    {
        if (UiMotion.ReducedMotion)
        {
            return false;
        }

        float half = Mathf.Max(12f, footprintWidth * 0.32f);
        for (int i = 0; i < DustPuffs; i++)
        {
            float t = i / (float)(DustPuffs - 1);
            float x = Mathf.Lerp(-half, half, t);
            float dir = t < 0.5f ? -1f : t > 0.5f ? 1f : 0f;
            float speed = 18f + 22f * Mathf.Abs(t - 0.5f) * 2f;
            var particle = new Particle
            {
                Position = groundCenter + new Vector2(x, -4f - (i % 2) * 3f),
                Velocity = new Vector2(dir * speed, -14f - 6f * (i % 3)),
                Age = 0f,
                Life = DustLife,
                Size = 8f + (i % 2) * 2f,
                Growth = 22f,
                Gravity = -10f,
                Color = DustColor,
                IsDust = true,
            };
            AddParticle(particle);
        }

        QueueRedraw();
        return true;
    }

    /// <summary>由 WorldRoot 每帧推进；smoke 可用固定步长直接调用。</summary>
    public void Advance(float delta)
    {
        if (delta <= 0f)
        {
            return;
        }

        bool changed = false;
        for (int i = _particleCount - 1; i >= 0; i--)
        {
            Particle particle = _particles[i];
            particle.Age += delta;
            if (particle.Age >= particle.Life)
            {
                _particleCount--;
                _particles[i] = _particles[_particleCount];
                _particles[_particleCount] = default;
                changed = true;
                continue;
            }

            particle.Velocity.Y += particle.Gravity * delta;
            particle.Position += particle.Velocity * delta;
            particle.Size += particle.Growth * delta;
            _particles[i] = particle;
            changed = true;
        }

        if (_floatActive)
        {
            _floatAge += delta;
            if (_floatAge >= _floatLife)
            {
                _floatActive = false;
                _floatText = string.Empty;
            }

            changed = true;
        }

        if (changed)
        {
            QueueRedraw();
        }
    }

    /// <summary>读档/重绑时清空全部在播特效，避免旧世界残留。</summary>
    public void Clear()
    {
        _particleCount = 0;
        Array.Clear(_particles);
        _floatActive = false;
        _floatText = string.Empty;
        _floatAge = 0f;
        QueueRedraw();
    }

    private void AddParticle(Particle particle)
    {
        if (_particleCount >= MaxParticles)
        {
            return;
        }

        _particles[_particleCount] = particle;
        _particleCount++;
    }

    public override void _Draw()
    {
        for (int i = 0; i < _particleCount; i++)
        {
            Particle particle = _particles[i];
            float t = Mathf.Clamp(particle.Age / Mathf.Max(0.001f, particle.Life), 0f, 1f);
            float alpha = particle.IsDust
                ? 1f - t
                : t < 0.65f ? 1f : (1f - t) / 0.35f;
            Color color = new(
                particle.Color.R,
                particle.Color.G,
                particle.Color.B,
                particle.Color.A * Mathf.Clamp(alpha, 0f, 1f));
            float size = Mathf.Max(2f, Mathf.Round(particle.Size));
            var rect = new Rect2(
                Mathf.Round(particle.Position.X - size * 0.5f),
                Mathf.Round(particle.Position.Y - size * 0.5f),
                size,
                size);
            DrawRect(rect, color);
        }

        if (!_floatActive)
        {
            return;
        }

        Font? font = ResourceCatalog.Instance.Font;
        if (font is null)
        {
            return;
        }

        float progress = Mathf.Clamp(_floatAge / Mathf.Max(0.001f, _floatLife), 0f, 1f);
        float fade = progress < 0.7f ? 1f : (1f - progress) / 0.3f;
        float rise = FloatRise * (1f - (1f - progress) * (1f - progress));
        Vector2 origin = new(
            Mathf.Round(_floatOrigin.X - FloatHalfWidth),
            Mathf.Round(_floatOrigin.Y - rise));
        Color fill = new(1f, 0.957f, 0.722f, Mathf.Clamp(fade, 0f, 1f));
        Color outline = new(InkColor.R, InkColor.G, InkColor.B, Mathf.Clamp(fade, 0f, 1f));
        DrawStringOutline(
            font,
            origin,
            _floatText,
            HorizontalAlignment.Center,
            FloatHalfWidth * 2f,
            FloatFontSize,
            4,
            outline);
        DrawString(
            font,
            origin,
            _floatText,
            HorizontalAlignment.Center,
            FloatHalfWidth * 2f,
            FloatFontSize,
            fill);
    }
}
