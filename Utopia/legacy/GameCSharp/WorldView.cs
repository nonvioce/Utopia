using System;
using System.Collections.Generic;
using GameCore;
using GameCore.World;
using Godot;
using SimCore.Domain.WorldCore;
using SimCore.Infra;

namespace Utopia.Presentation
{
    /// <summary>世界交互模式(建造/挖掘/常规;07 §7.3)。</summary>
    public enum WorldMode
    {
        Normal = 0,
        Build = 1,
        Dig = 2,
    }

    /// <summary>
    /// 世界视图(07 §7.1 WorldView):SDF 地形区块 + 采集物装饰 + 悬停高亮。
    /// 只读快照/地形查询与 C3 脏标记;所有编辑仍走 C1 命令。
    /// </summary>
    public partial class WorldView : Node2D
    {
        /// <summary>渲染半径(区块;与 WorldCore.LoadRadius 一致)。</summary>
        private const int RenderRadius = 6;

        /// <summary>区块边长世界像素。</summary>
        private const float ChunkPx = SdfField.ChunkCells * PresentationMath.CellSize;

        /// <summary>玩家可放置木地板方块 ID(M0 建造演示;SimCore 只校验阻挡,不解释该 ID)。</summary>
        public const ushort WoodBlockId = 5;

        private SimViewBridge _bridge = null!;
        private SdfJobSystem? _jobs;
        private Shader? _terrainShader;
        private Texture2D? _atlas;
        private Texture2D? _decorAtlas;
        private ImageTexture? _white;
        private HoverLayer? _hover;

        private readonly Dictionary<ChunkPos, ChunkView> _chunks = new Dictionary<ChunkPos, ChunkView>();
        private readonly Dictionary<ChunkPos, float> _dirty = new Dictionary<ChunkPos, float>();
        private readonly Dictionary<(int X, int Y), Sprite2D> _decor = new Dictionary<(int X, int Y), Sprite2D>();

        private float _rescan;
        private float _debugRedraw;
        private bool _debug;
        private int _readyCount;

        public WorldMode Mode { get; private set; } = WorldMode.Normal;

        private sealed class ChunkView
        {
            public Sprite2D Sprite = null!;
            public ShaderMaterial Material = null!;
            public ImageTexture? SdfTexture;
            public ImageTexture? EditTexture;
            public long RequestId;
            public bool Ready;
            public bool InRange;
        }

        /// <summary>注入桥接并加载资源(在 AddChild 之后调用)。</summary>
        public void Initialize(SimViewBridge bridge)
        {
            _bridge = bridge;
            ProcessPriority = 0;
            _jobs = new SdfJobSystem();

            _terrainShader = GD.Load<Shader>("res://shaders/terrain.gdshader");
            _atlas = GD.Load<Texture2D>("res://assets/terrain/terrain_atlas.png");
            _decorAtlas = GD.Load<Texture2D>("res://assets/terrain/decor_atlas.png");

            var img = Image.CreateEmpty(1, 1, false, Image.Format.Rgba8);
            img.SetPixel(0, 0, Colors.White);
            _white = ImageTexture.CreateFromImage(img);

            _hover = new HoverLayer { Name = "HoverHighlight", ZIndex = 10 };
            AddChild(_hover);

            bridge.WorldReset += ResetWorld;
            ResetWorld();
        }

        /// <summary>清空全部区块/装饰(开新档/读档)。</summary>
        private void ResetWorld()
        {
            foreach (ChunkView view in _chunks.Values)
                view.Sprite.QueueFree();
            _chunks.Clear();
            _dirty.Clear();
            foreach (Sprite2D s in _decor.Values)
                s.QueueFree();
            _decor.Clear();
            _rescan = 0f;
        }

        public void SetMode(WorldMode mode)
        {
            Mode = mode;
            _hover?.SetMode(mode);
        }

        public void SetHoverCell(Cell cell, bool valid)
        {
            _hover?.SetCell(cell, valid);
        }

        public void ClearHover() => _hover?.HideHighlight();

        public void ToggleDebug()
        {
            _debug = !_debug;
            _debugRedraw = 0f;
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (_bridge?.Engine == null || _jobs == null) return;

            float dt = (float)delta;

            // C3 脏标记:0x118 区块地形变更;0x119 单格(编辑掩码 + 装饰)。
            foreach (PresentationEvent ev in _bridge.Events)
            {
                if (ev.Kind == PresentationEventKind.TerrainChanged)
                {
                    MarkDirty(new ChunkPos(ev.X, ev.Y), 0.10f);
                }
                else if (ev.Kind == PresentationEventKind.BlockChanged)
                {
                    var cell = new Cell(ev.X, ev.Y);
                    MarkDirty(cell.ToChunk(), 0.04f);
                    RefreshDecor(cell);
                }
            }

            _rescan -= dt;
            if (_rescan <= 0f)
            {
                _rescan = 0.2f;
                EnsureChunks();
            }

            TickDirty(dt);
            DrainJobs();

            if (_debug)
            {
                _debugRedraw -= dt;
                if (_debugRedraw <= 0f)
                {
                    _debugRedraw = 0.25f;
                    QueueRedraw();
                }
            }
        }

        private void EnsureChunks()
        {
            Cell pc = _bridge.PlayerCell;
            ChunkPos center = pc.ToChunk();
            for (int dx = -RenderRadius; dx <= RenderRadius; dx++)
            {
                for (int dy = -RenderRadius; dy <= RenderRadius; dy++)
                {
                    if (dx * dx + dy * dy > RenderRadius * RenderRadius) continue;
                    var cp = new ChunkPos(center.X + dx, center.Y + dy);
                    bool loaded = _bridge.IsCellLoaded(cp.Origin());
                    if (!loaded) continue;
                    if (!_chunks.TryGetValue(cp, out ChunkView? view))
                    {
                        view = CreateChunk(cp);
                        _chunks.Add(cp, view);
                        ScanDecor(cp);
                    }
                    view.InRange = true;
                    UpdateVisible(view);
                }
            }

            // 半径外隐藏(SimCore 不卸载区块,M0 常驻内存)。
            foreach (KeyValuePair<ChunkPos, ChunkView> kv in _chunks)
            {
                ChunkPos cp = kv.Key;
                bool inRange = Math.Abs(cp.X - center.X) <= RenderRadius + 1 && Math.Abs(cp.Y - center.Y) <= RenderRadius + 1;
                if (kv.Value.InRange != inRange)
                {
                    kv.Value.InRange = inRange;
                    UpdateVisible(kv.Value);
                }
            }
        }

        private void UpdateVisible(ChunkView view)
        {
            view.Sprite.Visible = view.InRange && view.Ready;
        }

        private ChunkView CreateChunk(ChunkPos cp)
        {
            var mat = new ShaderMaterial { Shader = _terrainShader };
            mat.SetShaderParameter("atlas_tex", _atlas!);
            mat.SetShaderParameter("tile_rect", new Godot.Collections.Array<Vector4>
            {
                new Vector4(0f / 96f, 0f, 16f / 96f, 1f),
                new Vector4(16f / 96f, 0f, 16f / 96f, 1f),
                new Vector4(32f / 96f, 0f, 16f / 96f, 1f),
                new Vector4(48f / 96f, 0f, 16f / 96f, 1f),
                new Vector4(64f / 96f, 0f, 16f / 96f, 1f),
                new Vector4(80f / 96f, 0f, 16f / 96f, 1f),
            });

            var sprite = new Sprite2D
            {
                Name = $"Chunk_{cp.X}_{cp.Y}",
                Texture = _white,
                Centered = false,
                Material = mat,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                Position = new Vector2(cp.X * ChunkPx, cp.Y * ChunkPx),
                Scale = new Vector2(ChunkPx, ChunkPx),
                ZIndex = -100,
                Visible = false,
            };
            AddChild(sprite);

            var view = new ChunkView { Sprite = sprite, Material = mat };
            SubmitChunk(cp, view);
            return view;
        }

        private void MarkDirty(ChunkPos cp, float delay)
        {
            if (!_chunks.ContainsKey(cp)) return;
            if (!_dirty.TryGetValue(cp, out float t) || t < delay) _dirty[cp] = delay;
        }

        private void TickDirty(float dt)
        {
            if (_dirty.Count == 0) return;
            var ready = new List<ChunkPos>(4);
            foreach (ChunkPos cp in new List<ChunkPos>(_dirty.Keys))
            {
                float t = _dirty[cp] - dt;
                if (t <= 0f) ready.Add(cp);
                else _dirty[cp] = t;
            }
            for (int i = 0; i < ready.Count; i++)
            {
                ChunkPos cp = ready[i];
                _dirty.Remove(cp);
                if (_chunks.TryGetValue(cp, out ChunkView? view)) SubmitChunk(cp, view);
            }
        }

        /// <summary>构建 32×32 地形掩码 + 编辑掩码,提交 C7 工作线程(08 §8.1)。</summary>
        private void SubmitChunk(ChunkPos cp, ChunkView view)
        {
            int cells = SdfField.ChunkCells * SdfField.ChunkCells;
            var mask = new byte[cells];
            var edit = new byte[cells];
            Cell origin = cp.Origin();
            for (int y = 0; y < SdfField.ChunkCells; y++)
            {
                for (int x = 0; x < SdfField.ChunkCells; x++)
                {
                    var cell = new Cell(origin.X + x, origin.Y + y);
                    int i = y * SdfField.ChunkCells + x;
                    ushort block = _bridge.GetBlock(cell);
                    mask[i] = block == BlockIds.Stone ? SdfField.Stone : SdfField.Grass;
                    if (_bridge.TryGetOverride(cell, out ushort over))
                    {
                        edit[i] = over switch
                        {
                            BlockIds.Air => (byte)3,       // 清除格:草地硬边
                            BlockIds.Stone => (byte)2,     // 放置石块
                            BlockIds.PlacedStone => (byte)2, // 玩家石砖
                            _ => (byte)1,                  // 木地板/篝火等
                        };
                    }
                }
            }
            view.RequestId = _jobs!.Submit(cp, mask, edit);
        }

        private void DrainJobs()
        {
            _jobs!.Drain(64, result =>
            {
                if (!_chunks.TryGetValue(result.Chunk, out ChunkView? view)) return;
                if (!_jobs.IsLatest(result.Chunk, result.RequestId)) return;
                if (result.Error != null)
                {
                    GD.PushWarning($"SDF 区块 {result.Chunk}: {result.Error}");
                    return;
                }

                Image sdfImage = Image.CreateFromData(SdfField.TextureSize, SdfField.TextureSize, false,
                    Image.Format.Rgba8, result.Rgba);
                if (view.SdfTexture == null)
                {
                    view.SdfTexture = ImageTexture.CreateFromImage(sdfImage);
                    view.Material.SetShaderParameter("sdf_tex", view.SdfTexture);
                }
                else view.SdfTexture.Update(sdfImage);

                Image editImage = Image.CreateFromData(SdfField.ChunkCells, SdfField.ChunkCells, false,
                    Image.Format.R8, result.EditMask);
                if (view.EditTexture == null)
                {
                    view.EditTexture = ImageTexture.CreateFromImage(editImage);
                    view.Material.SetShaderParameter("edit_tex", view.EditTexture);
                }
                else view.EditTexture.Update(editImage);

                view.Ready = true;
                UpdateVisible(view);
                _readyCount++;
                if (_readyCount == 1 || _readyCount % 50 == 0)
                    GD.Print($"[Utopia] SDF 区块就绪 {_readyCount}(最新 {result.Chunk})");
            });
        }

        // ==================== 采集物装饰 ====================

        private void ScanDecor(ChunkPos cp)
        {
            Cell origin = cp.Origin();
            for (int y = 0; y < SdfField.ChunkCells; y++)
            {
                for (int x = 0; x < SdfField.ChunkCells; x++)
                {
                    var cell = new Cell(origin.X + x, origin.Y + y);
                    RefreshDecor(cell);
                }
            }
        }

        private void RefreshDecor(Cell cell)
        {
            ushort block = _bridge.GetBlock(cell);
            bool has = block == 3 || block == 4 || block == 8 || block == 9;
            if (!has)
            {
                if (_decor.TryGetValue((cell.X, cell.Y), out Sprite2D? old))
                {
                    old.QueueFree();
                    _decor.Remove((cell.X, cell.Y));
                }
                return;
            }

            if (!_decor.TryGetValue((cell.X, cell.Y), out Sprite2D? sprite))
            {
                sprite = new Sprite2D
                {
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                    ZIndex = -40,
                };
                AddChild(sprite);
                _decor[(cell.X, cell.Y)] = sprite;
            }

            var region = new Rect2(block == 3 ? 0f : 16f, 0f, 16f, 16f);
            sprite.Texture = new AtlasTexture { Atlas = _decorAtlas, Region = region };
            // 倒木/泉水复用矿石贴图并染色(M1 占位素材)
            sprite.Modulate = block switch
            {
                8 => new Color(0.78f, 0.55f, 0.32f),
                9 => new Color(0.35f, 0.6f, 0.95f),
                _ => Colors.White,
            };
            sprite.Position = new Vector2(
                PresentationMath.CellCenterPixel(cell.X),
                PresentationMath.CellCenterPixel(cell.Y) - (block == 3 ? 3f : 1f));
        }

        public override void _Draw()
        {
            if (!_debug) return;
            foreach (KeyValuePair<ChunkPos, ChunkView> kv in _chunks)
            {
                ChunkPos cp = kv.Key;
                ChunkView v = kv.Value;
                Color c = !v.Ready ? new Color(1f, 0.8f, 0.2f, 0.8f) : new Color(0.3f, 1f, 0.4f, 0.35f);
                var rect = new Rect2(cp.X * ChunkPx, cp.Y * ChunkPx, ChunkPx, ChunkPx);
                DrawRect(rect, c, false, 1f);
            }
        }

        public override void _ExitTree()
        {
            _jobs?.Dispose();
            _jobs = null;
        }
    }

    /// <summary>悬停格高亮覆盖层(零资产,07 §7.5/ADR-0011 修订)。</summary>
    public partial class HoverLayer : Node2D
    {
        private Cell _cell;
        private bool _visible;
        private bool _valid = true;
        private WorldMode _mode = WorldMode.Normal;

        public void SetMode(WorldMode mode)
        {
            _mode = mode;
            QueueRedraw();
        }

        public void SetCell(Cell cell, bool valid)
        {
            bool changed = !_visible || cell.X != _cell.X || cell.Y != _cell.Y || valid != _valid;
            _cell = cell;
            _valid = valid;
            _visible = true;
            if (changed) QueueRedraw();
        }

        public void HideHighlight()
        {
            _visible = false;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (!_visible) return;
            var rect = new Rect2(_cell.X * PresentationMath.CellSize, _cell.Y * PresentationMath.CellSize,
                PresentationMath.CellSize, PresentationMath.CellSize);
            Color fill;
            Color border;
            if (!_valid)
            {
                fill = new Color(1f, 0.25f, 0.2f, 0.16f);
                border = new Color(1f, 0.35f, 0.3f, 0.85f);
            }
            else if (_mode == WorldMode.Build)
            {
                fill = new Color(0.4f, 1f, 0.45f, 0.16f);
                border = new Color(0.5f, 1f, 0.55f, 0.9f);
            }
            else if (_mode == WorldMode.Dig)
            {
                fill = new Color(1f, 0.65f, 0.2f, 0.16f);
                border = new Color(1f, 0.7f, 0.25f, 0.9f);
            }
            else
            {
                fill = new Color(1f, 1f, 1f, 0.07f);
                border = new Color(1f, 1f, 1f, 0.55f);
            }
            DrawRect(rect, fill);
            DrawRect(rect, border, false, 1f);
        }
    }
}
