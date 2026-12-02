using System;
using System.Collections.Generic;
using SimCore.Components;
using SimCore.Content;
using SimCore.Infra;
using SimCore.Mech;
using SimCore.World;
using SimCore.Save;
using System.Text.Json.Nodes;
using DomainItem = SimCore.Domain.ItemCore;


namespace SimCore.Domain.WorldCore
{
    public sealed partial class WorldCore : IWorldQuery, ISaveSource
    {
        /// <summary>石地基高阈值百分比(越高石头越少):45 时石区约 61%,60 时约 27%。</summary>
        private const int StoneHeightPercent = 60;

        /// <summary>草地航道参数:每 N 格横/竖各一条 3 格宽、中心 ±Amplitude 摆动的草径。</summary>
        private const int PassagePeriod = 32;
        private const int PassageHalfWidth = 1;
        private const int PassageAmplitude = 8;

        /// <summary>
        /// 调试地形层:格 → 强制自然基底。仅测试/演示用(见 <see cref="DebugFillTerrain"/>),
        /// 不进存档、不参与确定性基线;空表时查询结果与正式地形完全一致。
        /// </summary>
        private readonly Dictionary<long, ushort> _debugTerrain = new Dictionary<long, ushort>();

        private ushort ForcedBase(Cell c)
            => _debugTerrain.Count != 0 && _debugTerrain.TryGetValue(PackCell(c), out ushort block)
                ? block : (ushort)0;

        /// <summary>
        /// 仅供测试/演示:把矩形区域强制设为指定方块并刷新自然基线/水域判定缓存。
        /// 不写玩家覆盖层、不进存档契约、不参与确定性基线;生产路径不得调用。
        /// 覆盖 <see cref="NaturalBase"/> 而非 <c>_overrides</c>,是为了让
        /// 「自然基底 = 草」与「可放置采集物」同时成立(覆盖层会占位阻止放置)。
        /// </summary>
        public void DebugFillTerrain(Cell origin, int width, int height, ushort blockId)
        {
            if (blockId == 0 || width <= 0 || height <= 0) return;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    var c = new Cell(origin.X + x, origin.Y + y);
                    EnsureLoaded(c);
                    _debugTerrain[PackCell(c)] = blockId;
                }
            // 强制基底改变了 NaturalBase,旧的水域判定(逐线程缓存)必须整体失效。
            _nearWaterCache = null;
        }

        /// <summary>
        /// 自然基底地形(忽略玩家覆盖与采集物;表现层 SDF 与采集物散布共用):
        /// 高度图阈值 → 草 / 石,再用周期草径切开石区。纯函数,只依赖世界种子。
        /// 调试地形层优先(仅测试布置时非空)。
        /// </summary>
        public ushort NaturalBase(Cell c)
        {
            ushort forced = ForcedBase(c);
            if (forced != 0) return forced;
            ushort overlay = OverlayBlock(c);
            if (overlay != 0) return overlay;
            bool drySpawn = IsDrySpawn(c);
            if (IsWaterCell(c, drySpawn)) return _worldGen.WaterBlock;
            if (IsBeach(c, drySpawn)) return BlockIds.Sand;
            return LandBase(c);
        }

        /// <summary>
        /// 批量计算区块自然基底(表现层建块用):水域先按 (32+2×beach_width)² 网格缓存,
        /// 沙滩判定直接查缓存,避免每格再扫 8 邻域。结果与逐格 <see cref="NaturalBase"/> 一致。
        /// </summary>
        public void FillNaturalBase(ChunkPos chunk, Span<ushort> output)
        {
            const int n = ChunkPos.Size;
            if (output.Length < n * n)
                throw new ArgumentException("输出缓冲区不足", nameof(output));
            Cell origin = chunk.Origin();
            int width = Math.Max(0, _worldGen.BeachWidth);
            int margin = width;
            int size = n + margin * 2;
            var water = new bool[size * size];
            for (int gy = 0; gy < size; gy++)
            {
                for (int gx = 0; gx < size; gx++)
                {
                    var c = new Cell(origin.X + gx - margin, origin.Y + gy - margin);
                    water[gy * size + gx] = IsWaterCell(c, IsDrySpawn(c));
                }
            }
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    var c = new Cell(origin.X + x, origin.Y + y);
                    ushort forced = ForcedBase(c);
                    if (forced != 0)
                    {
                        output[y * n + x] = forced;
                        continue;
                    }
                    ushort overlay = OverlayBlock(c);
                    if (overlay != 0)
                    {
                        output[y * n + x] = overlay;
                        continue;
                    }
                    int gx = x + margin;
                    int gy = y + margin;
                    if (water[gy * size + gx])
                    {
                        output[y * n + x] = _worldGen.WaterBlock;
                        continue;
                    }
                    bool drySpawn = IsDrySpawn(c);
                    if (width > 0 && !drySpawn && HasWaterNeighbor(water, size, gx, gy, width))
                    {
                        output[y * n + x] = BlockIds.Sand;
                        continue;
                    }
                    output[y * n + x] = LandBase(c);
                }
            }
        }

        private static bool HasWaterNeighbor(bool[] water, int size, int gx, int gy, int width)
        {
            for (int dy = -width; dy <= width; dy++)
            {
                for (int dx = -width; dx <= width; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    if (water[(gy + dy) * size + (gx + dx)]) return true;
                }
            }
            return false;
        }

        /// <summary>陆地基底(草/石):群系权重 → 石地成片 → 周期草径;不含水域/沙滩判定。</summary>
        private ushort LandBase(Cell c)
        {
            // 群系地表权重(草/石);水已在 IsWaterCell 处理。石地使用低频噪声成片，
            // 不再逐格散点。全 0 = 回退旧高度阈值。
            ushort biome = BiomeAt(c);
            if (biome != 0 && _content.TryGetBiome(biome, out BiomeDto bdto))
            {
                int landTotal = bdto.GrassWeight + bdto.StoneWeight;
                if (landTotal > 0)
                {
                    int stonePct = bdto.StoneWeight * 10000 / landTotal;
                    int n = ValueNoise(_worldSeed ^ 0x8A5CD789635D2DFFUL, c.X, c.Y,
                        Math.Max(4, _worldGen.StoneScale));
                    bool stone = n < stonePct * 65536 / 10000;
                    // 石区被横竖两组蜿蜒草径贯穿:石墙无法把草地围死,玩家可沿草径穿行。
                    if (stone && IsGrassPassage(c)) return BlockIds.Grass;
                    return stone ? BlockIds.Stone : BlockIds.Grass;
                }
            }

            Fp32 height = HeightNoise(_worldSeed, c);
            bool fallbackStone = height.Raw >= Fp32.FromRatio(StoneHeightPercent, 100).Raw;
            if (fallbackStone && IsGrassPassage(c)) return BlockIds.Grass;
            return fallbackStone ? BlockIds.Stone : BlockIds.Grass;
        }

        private bool IsDrySpawn(Cell c)
        {
            long spawnDist = (long)c.X * c.X + (long)c.Y * c.Y;
            int dry = _worldGen.SpawnDryRadius;
            if (dry > 0 && spawnDist <= (long)dry * dry) return true;
            return IsTownDry(c);
        }

        /// <summary>海/河/湖/群系水塘(不含沙滩;避免递归)。</summary>
        private bool IsWaterCell(Cell c, bool drySpawn)
        {
            if (drySpawn) return false; // 出生半径内强制干燥(原逻辑两条分支都要求 !drySpawn)
            Fp32 elevation = ElevationNoise(c);
            if (elevation.Raw < _worldGen.SeaLevel.Raw
                || IsRiver(c)
                || IsLake(c, elevation.Raw))
                return true;

            ushort biome = BiomeAt(c);
            if (biome != 0 && _content.TryGetBiome(biome, out BiomeDto bdto))
            {
                int total = bdto.GrassWeight + bdto.StoneWeight + bdto.WaterWeight;
                if (total > 0 && bdto.WaterWeight > 0)
                {
                    int waterPct = bdto.WaterWeight * 10000 / total;
                    int n = ValueNoise(_worldSeed ^ 0xC13FA9A902A6328FUL, c.X, c.Y,
                        Math.Max(4, _worldGen.WaterScale));
                    return n < waterPct * 65536 / 10000;
                }
            }
            return false;
        }

        /// <summary>水域周围 beach_width 格陆地变为沙滩(8 邻域方形过渡)。</summary>
        private bool IsBeach(Cell c, bool drySpawn)
        {
            int width = _worldGen.BeachWidth;
            if (width <= 0 || drySpawn) return false;
            for (int dy = -width; dy <= width; dy++)
                for (int dx = -width; dx <= width; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    var n = new Cell(c.X + dx, c.Y + dy);
                    if (IsWaterCell(n, IsDrySpawn(n))) return true;
                }
            return false;
        }

        /// <summary>大陆度(低八度) + 细节(双八度)的加权高度(0..1)。</summary>
        private Fp32 ElevationNoise(Cell c)
        {
            Fp32 low = Fp32.FromRaw(ValueNoise(_worldSeed ^ 0xD1B54A32D192ED03UL,
                c.X, c.Y, _worldGen.ContinentScale));
            Fp32 detail = HeightNoise(_worldSeed, c);
            Fp32 w = Fp32.Clamp(_worldGen.ContinentWeight, Fp32.Zero, Fp32.One);
            return low * w + detail * (Fp32.One - w);
        }

        /// <summary>周期蜿蜒河道:横/竖各每 river_scale 格一条,保证河流连续并互相连通。</summary>
        private bool IsRiver(Cell c)
        {
            int period = Math.Max(16, _worldGen.RiverScale);
            int half = period / 2;
            int width = Math.Max(1, _worldGen.RiverWidth);
            int amplitude = Math.Max(1, period / 4);

            int bandX = Cell.FloorDiv(c.X, period);
            int centerX = bandX * period + half
                          + RiverOffset(_worldSeed ^ 0x94D049BB133111EBUL, c.Y, amplitude);
            if (Math.Abs(c.X - centerX) <= width) return true;

            int bandY = Cell.FloorDiv(c.Y, period);
            int centerY = bandY * period + half
                          + RiverOffset(_worldSeed ^ 0x2545F4914F6CDD1DUL, c.X, amplitude);
            return Math.Abs(c.Y - centerY) <= width;
        }

        private static int RiverOffset(ulong seed, int along, int amplitude)
        {
            const int lattice = 32;
            int g = Cell.FloorDiv(along, lattice);
            int f = along - g * lattice;
            Fp32 t = Smooth(Fp32.FromRatio(f, lattice));
            Fp32 value = Lerp(Fp32.FromRaw(Hash16(seed, g, 0)),
                Fp32.FromRaw(Hash16(seed, g + 1, 0)), t);
            int offset = (int)(((long)value.Raw * (2 * amplitude + 1)) >> 16);
            return offset - amplitude;
        }

        /// <summary>湖泊:低频噪声低于阈值,且高度接近海平面。</summary>
        private bool IsLake(Cell c, int elevationRaw)
        {
            int v = ValueNoise(_worldSeed ^ 0x165667B19E3779F9UL, c.X, c.Y, _worldGen.LakeScale);
            Fp32 level = Fp32.FromRatio(v, 65536);
            if (level.Raw >= _worldGen.LakeThreshold.Raw) return false;
            Fp32 limit = _worldGen.SeaLevel + _worldGen.LakeDepth;
            return elevationRaw <= limit.Raw;
        }

        /// <summary>
        /// 半径内是否有自然水域(方形扫描;确定性纯函数)。
        /// 逐线程缓存 (cell,radius)→结果:农场每 10 tick 对同一地块重复查询,
        /// 49 格 NaturalBase 扫描(含 8 邻域沙滩判定)是历史热路径;缓存只影响性能,
        /// 世界生成仍是纯函数,缓存上限后整体清空,避免无界增长。
        /// </summary>
        public bool NearWater(Cell c, int radius)
        {
            int r = Math.Clamp(radius, 0, 16);
            // 覆盖层受 WorldContentEnabled / Boss 巢穴影响,必须一起进 key;
            // 否则开关切换或 SetBossLair 后旧缓存会返回过期结果。
            var key = (c.X, c.Y, r, WorldContentEnabled, _lairCell.X, _lairCell.Y);
            var cache = _nearWaterCache;
            if (cache == null || _nearWaterWorldSeed != _worldSeed)
            {
                cache = new Dictionary<(int X, int Y, int R, bool Content, int LairX, int LairY), bool>();
                _nearWaterCache = cache;
                _nearWaterWorldSeed = _worldSeed;
            }
            if (cache.TryGetValue(key, out bool cached))
                return cached;
            bool result = false;
            for (int dy = -r; dy <= r && !result; dy++)
                for (int dx = -r; dx <= r; dx++)
                    if (NaturalBase(new Cell(c.X + dx, c.Y + dy)) == _worldGen.WaterBlock)
                    {
                        result = true;
                        break;
                    }
            if (cache.Count >= 8192) cache.Clear();
            cache[key] = result;
            return result;
        }

        [ThreadStatic] private static Dictionary<(int X, int Y, int R, bool Content, int LairX, int LairY), bool>? _nearWaterCache;
        [ThreadStatic] private static ulong _nearWaterWorldSeed;

        /// <summary>格是否落在周期草径上(横/竖各每 32 格一条,3 格宽)。</summary>
        private bool IsGrassPassage(Cell c)
        {
            int bandX = Cell.FloorDiv(c.X, PassagePeriod);
            int bandY = Cell.FloorDiv(c.Y, PassagePeriod);
            int centerX = bandX * PassagePeriod + PassagePeriod / 2
                          + PassageJitter(_worldSeed ^ 0x5DEECE66DUL, c.Y);
            int centerY = bandY * PassagePeriod + PassagePeriod / 2
                          + PassageJitter(_worldSeed ^ 0x27D4EB2F165667C5UL, c.X);
            return Math.Abs(c.X - centerX) <= PassageHalfWidth
                   || Math.Abs(c.Y - centerY) <= PassageHalfWidth;
        }

        /// <summary>草径中心的平滑摆动(沿走廊方向值噪声,振幅 ±PassageAmplitude,逐格变化 ≤ 1)。</summary>
        private static int PassageJitter(ulong seed, int along)
        {
            const int lattice = 32;
            int g = Cell.FloorDiv(along, lattice);
            int f = along - g * lattice;
            Fp32 t = Smooth(Fp32.FromRatio(f, lattice));
            Fp32 value = Lerp(Fp32.FromRaw(Hash16(seed, g, 0)), Fp32.FromRaw(Hash16(seed, g + 1, 0)), t);
            int jitter = (int)(((long)value.Raw * (2 * PassageAmplitude + 1)) >> 16);
            return jitter - PassageAmplitude;
        }

        /// <summary>难度节点密度百分比(100 = 原密度;Task 8 由 SimEngine 注入)。</summary>
        private int _nodeDensityPct = 100;

        /// <summary>设置节点密度百分比(10..300;100 = 不缩放)。</summary>
        public void SetNodeDensityPct(int pct) => _nodeDensityPct = Math.Clamp(pct, 10, 300);

        /// <summary>
        /// 8×8 补丁密度:20% 荒地(0)、60% 普通(100%)、20% 富集(150%),再乘难度密度。
        /// 纯函数,只依赖世界种子与格坐标;不消耗随机流。
        /// </summary>
        private int ScatterDensityPct(Cell c)
        {
            ulong h = ScatterHash(_worldSeed ^ 0x6A09E667F3BCC909UL, new Cell(c.X >> 3, c.Y >> 3), 11);
            int p = (int)(h % 100);
            int pct = p < 20 ? 0 : p < 80 ? 100 : 150;
            return pct * _nodeDensityPct / 100;
        }

        /// <summary>构建采集物散布缓存(全局表 + 每群系覆盖表;句柄升序 = 稳定序)。</summary>
        private void EnsureScatterCache()
        {
            if (_scatterReady) return;
            var global = new ScatterTable();
            var grass = new List<ScatterEntry>();
            var stone = new List<ScatterEntry>();
            for (ushort g = 1; _content.TryGetGatherable(g, out GatherableDto dto); g++)
            {
                if (dto.ScatterWeight <= 0) continue;
                if (dto.ScatterBase == GatherableScatterBase.Stone)
                    stone.Add(new ScatterEntry(dto, dto.ScatterWeight));
                else
                    grass.Add(new ScatterEntry(dto, dto.ScatterWeight));
            }
            FillScatter(global, grass, stone);
            _globalScatter = global;

            for (ushort h = 1; h <= _content.BiomeCount; h++)
            {
                if (!_content.TryGetBiome(h, out BiomeDto biome)) continue;
                if (!biome.HasScatter)
                {
                    _scatterByBiome[h] = global; // 继承全局表
                    continue;
                }
                var bGrass = new List<ScatterEntry>();
                var bStone = new List<ScatterEntry>();
                for (int i = 0; i < biome.Scatter.Length; i++)
                {
                    BiomeScatterEntry e = biome.Scatter[i];
                    if (e.Weight <= 0) continue;
                    if (!_content.TryGetGatherable(e.Gatherable, out GatherableDto dto)) continue;
                    var entry = new ScatterEntry(dto, e.Weight);
                    if (dto.ScatterBase == GatherableScatterBase.Stone) bStone.Add(entry);
                    else bGrass.Add(entry);
                }
                var table = new ScatterTable();
                FillScatter(table, bGrass, bStone);
                _scatterByBiome[h] = table;
            }
            _scatterReady = true;
        }

        private static void FillScatter(ScatterTable table, List<ScatterEntry> grass, List<ScatterEntry> stone)
        {
            table.Grass = grass.ToArray();
            table.Stone = stone.ToArray();
            for (int i = 0; i < table.Grass.Length; i++) table.GrassTotal += table.Grass[i].Weight;
            for (int i = 0; i < table.Stone.Length; i++) table.StoneTotal += table.Stone[i].Weight;
        }

        /// <summary>格哈希(seed ^ 坐标混洗 ^ 可选句柄;散布时句柄传 0,低 64 位均匀,确定性)。</summary>
        private static ulong ScatterHash(ulong seed, Cell c, ushort gatherableId)
        {
            ulong z = seed
                      ^ ((ulong)(uint)c.X * 0x9E3779B97F4A7C15)
                      ^ ((ulong)(uint)c.Y * 0xBF58476D1CE4E5B9)
                      ^ ((ulong)gatherableId * 0x94D049BB133111EB);
            z += 0x9E3779B97F4A7C15;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            return z ^ (z >> 31);
        }

        // 群系句柄(表现层按群系选地面瓦片;M0 气候带仍单一是温带)。
        public const int BiomeTemperate = 0;
        public const int BiomeDesert = 1;
        public const int BiomeShroom = 2;
        public const int BiomeVolcano = 3;
        public const int BiomeSnow = 4;
        public const int BiomeAutumn = 5;
        public const int BiomeRuins = 6;

        /// <summary>出生地半径(格):该范围内强制温带,避免开局落在极端群系。</summary>
        private const int BiomeSafeRadius = 120;

        public ClimateSample SampleClimate(Cell c)
        {
            // 气候带来自群系内容表(温度 0 寒/1 温/2 热;湿度 0 干/1 中/2 湿)。
            ushort biome = BiomeAt(c);
            if (biome != 0 && _content.TryGetBiome(biome, out BiomeDto dto))
            {
                byte hum = dto.HumBand;
                if (hum < 2 && NearWater(c, 3)) hum++; // 水域附近湿度自动升高
                return new ClimateSample(dto.TempBand, hum, biome);
            }
            return new ClimateSample(1, 1, biome);
        }

        /// <summary>
        /// 群系(纯函数,只依赖世界种子):96 格群系单元 + 双八度域扭曲边界。
        /// 参考 Minecraft 的多噪声气候参数思路:先在群系单元中心采连续温度/湿度场,
        /// 再按各群系 data/biomes 的 climate 目标距离筛选候选,最后用格哈希按 weight
        /// 在候选内抽取。这样雪原只会出现在冷区、沙漠/火山集中在热干区,
        /// 避免旧版"纯哈希团块"把雪原和火山随机贴在一起。
        /// 返回内容表句柄(1..N;0 = 数据缺失);气候与采集物散布按该群系生效。
        /// </summary>
        public ushort BiomeAt(Cell c)
        {
            long dx = c.X, dy = c.Y;
            if (dx * dx + dy * dy <= (long)BiomeSafeRadius * BiomeSafeRadius)
                return BiomeHandle(BiomeTemperate);
            int wx = c.X + BiomeWarp(c.X, c.Y,
                _worldSeed ^ 0xC2B2AE3D27D4EB4FUL, _worldSeed ^ 0x85EBCA77C2B2AE63UL);
            int wy = c.Y + BiomeWarp(c.X, c.Y,
                _worldSeed ^ 0x165667B19E3779F9UL, _worldSeed ^ 0x27D4EB2F165667C5UL);
            int cellX = Cell.FloorDiv(wx, BiomeCell);
            int cellY = Cell.FloorDiv(wy, BiomeCell);
            long key = ((long)(uint)cellX << 32) | (uint)cellY;
            // 逐线程只看最近一个群系单元:区块生成按行扫描,命中率极高;
            // 不引入跨线程可变缓存,保证 SimCore 线程安全与确定性。
            // 必须同时校验世界种子:缓存是 ThreadStatic,同线程多引擎(测试/重开档)
            // 会复用字段,只比 cell key 会把上一个世界的群系错误返回。
            if (_lastBiomeValid && _lastBiomeWorldSeed == _worldSeed && key == _lastBiomeCellKey)
                return _lastBiomeCellValue;
            ushort biome = SelectBiomeForCell(cellX, cellY);
            _lastBiomeWorldSeed = _worldSeed;
            _lastBiomeCellKey = key;
            _lastBiomeCellValue = biome;
            _lastBiomeValid = true;
            return biome;
        }

        /// <summary>在单个群系单元内按气候目标 + 数据权重抽取群系。</summary>
        private ushort SelectBiomeForCell(int cellX, int cellY)
        {
            int cx = cellX * BiomeCell + BiomeCell / 2;
            int cy = cellY * BiomeCell + BiomeCell / 2;
            int temperature = ClimateField(cx, cy,
                BiomeTempSeedA, BiomeTempSeedB, 512, 128);
            int humidity = ClimateField(cx, cy,
                BiomeHumSeedA, BiomeHumSeedB, 384, 96);

            Span<int> weights = stackalloc int[BiomeStyleIds.Length];
            Span<int> dists = stackalloc int[BiomeStyleIds.Length];
            int best = int.MaxValue;
            for (int i = 0; i < BiomeStyleIds.Length; i++)
            {
                dists[i] = int.MaxValue;
                weights[i] = 0;
                ushort handle = _biomeHandles[i];
                if (handle == 0 || !_content.TryGetBiome(handle, out BiomeDto b)) continue;
                int targetTemp = ClimateTarget(b.TempBand, false);
                int targetHum = ClimateTarget(b.HumBand, true);
                int dist = Math.Abs(temperature - targetTemp) + Math.Abs(humidity - targetHum);
                dists[i] = dist;
                if (dist < best) best = dist;
                int w = b.Weight;
                if (w <= 0) w = BiomeDefaultWeight[i];
                weights[i] = w;
            }
            if (best == int.MaxValue) return BiomeHandle(BiomeTemperate);

            // 只保留与最优气候相近的候选:同气候目标的群系(温带/秋林、沙漠/火山)
            // 继续按数据 weight 竞争,稀有群系不会被气候距离直接淘汰。
            int total = 0;
            for (int i = 0; i < BiomeStyleIds.Length; i++)
            {
                if (dists[i] <= best + BiomeClimateTolerance) total += weights[i];
                else weights[i] = 0;
            }
            if (total <= 0)
                return BiomeHandle(BiomeTemperate);
            int seed = Hash16(_worldSeed ^ 0x517CC1B727220A95UL, cellX, cellY);
            int roll = seed % total;
            for (int i = 0; i < BiomeRollOrder.Length; i++)
            {
                int style = BiomeRollOrder[i];
                if (weights[style] <= 0) continue;
                roll -= weights[style];
                if (roll < 0) return BiomeHandle(style);
            }
            return BiomeHandle(BiomeTemperate);
        }

        /// <summary>气候目标值(0..65535):冷/中/热、干/中/湿。</summary>
        private static int ClimateTarget(byte band, bool humidity) => band switch
        {
            0 => humidity ? BiomeClimateHumDry : BiomeClimateTempCold,
            2 => humidity ? BiomeClimateHumWet : BiomeClimateTempHot,
            _ => 32768,
        };

        /// <summary>双八度连续气候场(0..65535),粗八度定大区、细八度扰动边界。</summary>
        private static int ClimateField(int x, int y, ulong seedA, ulong seedB, int coarse, int fine)
        {
            int a = ValueNoise(seedA, x, y, coarse);
            int b = ValueNoise(seedB, x, y, fine);
            return (a * 7 + b * 3) / 10;
        }

        private ushort BiomeHandle(int style)
            => _biomeHandles[style] != 0 ? _biomeHandles[style] : _biomeHandles[BiomeTemperate];

        /// <summary>群系单元尺寸(格)与边界扭曲(双八度 ±32 / ±10 格)。</summary>
        private const int BiomeCell = 96;

        /// <summary>气候目标:冷/热与干/湿的 0..65535 目标值;中带固定在 32768。</summary>
        private const int BiomeClimateTempCold = 20000;
        private const int BiomeClimateTempHot = 48000;
        private const int BiomeClimateHumDry = 24000;
        private const int BiomeClimateHumWet = 54000;
        /// <summary>气候候选容差:同气候目标的群系继续按 weight 竞争。</summary>
        private const int BiomeClimateTolerance = 6000;

        private static readonly ulong BiomeTempSeedA = 0x9E7A6B5C4D3E2F10UL;
        private static readonly ulong BiomeTempSeedB = 0xA1B2C3D4E5F60718UL;
        private static readonly ulong BiomeHumSeedA = 0xB3C4D5E6F708192AUL;
        private static readonly ulong BiomeHumSeedB = 0xC5D6E7F8091A2B3CUL;

        [ThreadStatic] private static bool _lastBiomeValid;
        [ThreadStatic] private static ulong _lastBiomeWorldSeed;
        [ThreadStatic] private static long _lastBiomeCellKey;
        [ThreadStatic] private static ushort _lastBiomeCellValue;

        /// <summary>旧默认权重(索引 = BiomeStyleIds 顺序)。</summary>
        private static readonly int[] BiomeDefaultWeight = { 40, 14, 12, 8, 10, 10, 6 };
        /// <summary>加权抽取顺序(与旧硬编码顺序一致,减少基线漂移)。</summary>
        private static readonly int[] BiomeRollOrder = { 0, 1, 2, 5, 4, 3, 6 };

        private static int BiomeWarp(int x, int y, ulong seedA, ulong seedB)
        {
            long a = ValueNoise(seedA, x, y, 64) - 32768;
            long b = ValueNoise(seedB, x, y, 24) - 32768;
            return (int)((a * 64) / 65536 + (b * 20) / 65536);
        }

        /// <summary>区块代价图(M3;32×32,0 = 阻挡,1 = 通行;不含机器动态占用)。</summary>
        public ReadOnlySpan<byte> CostMap(ChunkPos chunk)
        {
            var costs = new byte[ChunkPos.Size * ChunkPos.Size];
            Cell origin = chunk.Origin();
            for (int y = 0; y < ChunkPos.Size; y++)
            {
                for (int x = 0; x < ChunkPos.Size; x++)
                {
                    ushort block = GetBlock(new Cell(origin.X + x, origin.Y + y));
                    costs[y * ChunkPos.Size + x] = IsBlocked(block) ? (byte)0 : (byte)1;
                }
            }
            return costs;
        }

        /// <summary>
        /// 自然刷怪采样(M4):亮度按昼夜相位(黄昏/夜晚 0,其余 15);仅草方块可刷。
        /// 具体种族/权重/距离条件由 EntityCore 读群系 spawn_rules 决定。
        /// </summary>
        public SpawnRuleSample SampleSpawnRule(Cell c)
        {
            ushort block = GetBlock(c);
            int phase = (int)Calendar.PhaseOfTick(_tick);
            byte light = phase >= (int)Calendar.Phase.Dusk ? (byte)0 : (byte)15;
            return new SpawnRuleSample(light, block, block == BlockIds.Grass);
        }

        public bool IsCellLoaded(Cell c) => _loadedChunks.Contains(c.ToChunk());

        public WeatherSample Weather => _weather;

        /// <summary>玩家当前所在区块(读档恢复加载范围)。</summary>
        public EntityId PlayerEntity => _player;

        /// <summary>清空移动路径与玩家引用(读档重建前)。</summary>
        public void ResetForLoad()
        {
            _paths.Clear();
            _pathGoals.Clear();
            _lastMovedTick.Clear();
            _loadedChunks.Clear();
            _loadQueue.Clear();
            _overrides.Clear();
            ClearLoadMarksForLoad();
            ClearWorkAreasForLoad(); // B2a:工作区与队友绑定
            _player = default;
            _lastPhase = -1;
            _lastSeason = -1;
            _dodges.Clear();
            _dodgeReady.Clear();
        }

        /// <summary>
        /// 体感环境温度(℃):季节基线 + 天气偏移 + 昼夜偏移(M1)。
        /// 天气偏移:晴 0 / 雨 -2 / 雪 -6 / 风暴 -4;昼夜:黎明 -2 / 白天 0 / 黄昏 -1 / 夜晚 -4。
        /// </summary>
        public Fp32 AmbientTemperature(Cell c)
        {
            byte term = Calendar.TermOfDay(Calendar.DayOfYear(_tick));
            ClimateSample climate = SampleClimate(c);
            Fp32 temp = Calendar.TermTemperatureBaseline(term, climate.Encoded);
            int weatherOffset = _weather.Weather switch
            {
                WeatherKind.Rain => -2,
                WeatherKind.Snow => -6,
                WeatherKind.Storm => -4,
                _ => 0,
            };
            int phaseOffset = Calendar.PhaseOfTick(_tick) switch
            {
                Calendar.Phase.Dawn => -2,
                Calendar.Phase.Dusk => -1,
                Calendar.Phase.Night => -4,
                _ => 0,
            };
            return temp + Fp32.FromInt(weatherOffset + phaseOffset);
        }

        // ==================== 地形纯函数(单群系高度图) ====================

        /// <summary>双八度值噪声高度(0..1):格点哈希 + smoothstep 插值,全程定点,逐位确定。</summary>
        internal static Fp32 HeightNoise(ulong worldSeed, Cell c)
        {
            Fp32 low = Fp32.FromRaw(ValueNoise(worldSeed, c.X, c.Y, 8));
            Fp32 high = Fp32.FromRaw(ValueNoise(worldSeed ^ 0x9E3779B97F4A7C15, c.X, c.Y, 32));
            return low * Fp32.FromRatio(7, 10) + high * Fp32.FromRatio(3, 10);
        }

        /// <summary>单八度值噪声:四角格点哈希(低 16 位 → 0..1 定点)双线性 + smoothstep 插值。</summary>
        private static int ValueNoise(ulong seed, int x, int y, int lattice)
        {
            int gx = Cell.FloorDiv(x, lattice);
            int gy = Cell.FloorDiv(y, lattice);
            int fx = x - gx * lattice; // 0..lattice-1
            int fy = y - gy * lattice;

            int v00 = Hash16(seed, gx, gy);
            int v10 = Hash16(seed, gx + 1, gy);
            int v01 = Hash16(seed, gx, gy + 1);
            int v11 = Hash16(seed, gx + 1, gy + 1);

            Fp32 wx = Smooth(Fp32.FromRatio(fx, lattice));
            Fp32 wy = Smooth(Fp32.FromRatio(fy, lattice));

            Fp32 top = Lerp(Fp32.FromRaw(v00), Fp32.FromRaw(v10), wx);
            Fp32 bottom = Lerp(Fp32.FromRaw(v01), Fp32.FromRaw(v11), wx);
            return Lerp(top, bottom, wy).Raw;
        }

        private static Fp32 Lerp(Fp32 a, Fp32 b, Fp32 t) => a + (b - a) * t;

        /// <summary>smoothstep:t²(3-2t),定点运算。</summary>
        private static Fp32 Smooth(Fp32 t)
        {
            Fp32 two = Fp32.FromInt(2);
            return t * t * (Fp32.FromInt(3) - two * t);
        }

        /// <summary>格点哈希:坐标 + 种子混洗后取低 16 位(0..65535)。</summary>
        private static int Hash16(ulong seed, int gx, int gy)
        {
            ulong z = seed ^ ((ulong)(uint)gx * 0x9E3779B97F4A7C15) ^ ((ulong)(uint)gy * 0xBF58476D1CE4E5B9);
            z += 0x9E3779B97F4A7C15;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            z ^= z >> 31;
            return (int)(z & 0xFFFF);
        }

        // ==================== 差异表 ====================

        private static long PackCell(Cell c) => ((long)(uint)c.X << 32) | (uint)c.Y;

        private bool HasOverride(Cell c)
        {
            return _overrides.TryGetValue(c.ToChunk(), out Dictionary<long, ushort>? map) && map.ContainsKey(PackCell(c));
        }

        /// <summary>
        /// 取格覆盖方块(0 = 无覆盖;02 §2.8 只读查询)。
        /// 表现层编辑掩码用:覆盖格硬边渲染,不参与 SDF 融合(ADR-0011 修订)。
        /// </summary>
        public ushort GetOverride(Cell c)
        {
            return _overrides.TryGetValue(c.ToChunk(), out Dictionary<long, ushort>? map)
                   && map.TryGetValue(PackCell(c), out ushort over)
                ? over : (ushort)0;
        }

        /// <summary>
        /// 尝试取格覆盖方块(区分"无覆盖"与"覆盖为 Air(0)"——表现层编辑掩码用)。
        /// </summary>
        public bool TryGetOverride(Cell c, out ushort blockId)
        {
            blockId = 0;
            return _overrides.TryGetValue(c.ToChunk(), out Dictionary<long, ushort>? map)
                   && map.TryGetValue(PackCell(c), out blockId);
        }

        private void SetOverride(Cell c, ushort blockId)
        {
            ChunkPos cp = c.ToChunk();
            if (!_overrides.TryGetValue(cp, out Dictionary<long, ushort>? map))
            {
                map = new Dictionary<long, ushort>();
                _overrides.Add(cp, map);
            }
            map[PackCell(c)] = blockId;
        }

        private void RemoveOverride(Cell c)
        {
            if (_overrides.TryGetValue(c.ToChunk(), out Dictionary<long, ushort>? map))
                map.Remove(PackCell(c));
        }

        /// <summary>方块是否阻挡移动/视线(自然石头与玩家铺设石砖阻挡;M1;门族关闭态阻挡,B3c/B4b)。</summary>
        public static bool IsBlocked(ushort blockId) => blockId == BlockIds.Stone || blockId == BlockIds.PlacedStone
            || blockId == BlockIds.Water || blockId == BlockIds.Fence
            || blockId == BlockIds.Workbench || blockId == BlockIds.QuestBoard
            || DoorFamilies.IsClosed(blockId);

        /// <summary>当前 tick(AmbientTemperature 等查询用)。</summary>
        private ulong _tick;

        /// <summary>MovedSinceLastScan 判定(IPassiveQuery 用):最近 K tick 内移动过。</summary>
        public bool MovedRecently(EntityId id, ulong nowTick)
        {
            return _lastMovedTick.TryGetValue(id, out ulong last) && nowTick - last < TriggerDispatcher.PeriodicInterval;
        }

        // ==================== ISaveSource(06 §6.9:区块差异表) ====================

        /// <summary>写出:区块差异表(Region 差异,zlib 压缩;未加载区块不写——差异表只含玩家改过的地方)。</summary>
        public void WriteSave(SaveWriter w)
        {
            JsonObject s = w.Section("world");
            s["region"] = Convert.ToBase64String(RegionCodec.Encode(_overrides));
            // M1:天气状态(只存当前态 + 下次转移 tick,中间值重算,06 §6.2)
            var weather = new JsonObject
            {
                ["kind"] = (int)_weather.Weather,
                ["temp"] = _weather.Temperature.Raw,
                ["humidity"] = _weather.Humidity.Raw,
                ["next"] = _nextWeatherTick,
            };
            s["weather"] = weather;
            (ulong ws0, ulong ws1) = _weatherRng.State;
            s["weather_rng"] = new JsonObject { ["s0"] = ws0, ["s1"] = ws1 };
            WriteLoadMarkSave(s); // B1:常加载区块集合
            WriteWorkAreaSave(s); // B2a:工作区与队友绑定
        }

        /// <summary>读回:重建区块差异表与天气状态(读档后随区块加载重算 SDF——衍生数据不入存档)。</summary>
        public void LoadSave(SaveReader r)
        {
            _overrides.Clear();
            _paths.Clear();
            _pathGoals.Clear();
            _lastMovedTick.Clear();
            _lastPhase = -1;
            _lastSeason = -1;
            JsonObject? s = r.Section("world");
            if (s == null) return;
            LoadLoadMarkSave(s); // B1:旧档缺字段 = 空集合
            if (s["region"] is JsonValue v)
            {
                foreach (KeyValuePair<ChunkPos, Dictionary<long, ushort>> kv in RegionCodec.Decode(Convert.FromBase64String(v.GetValue<string>())))
                    _overrides[kv.Key] = kv.Value;
            }
            // B2a:在区块覆盖读回后解析工作区,锚点方块校验才能看到玩家放置的标记。
            LoadWorkAreaSave(s); // 旧档缺字段 = 无工作区
            if (s["weather"] is JsonObject weather)
            {
                _weather = new WeatherSample(
                    (byte)(weather["kind"]?.GetValue<int>() ?? 0),
                    Fp32.FromRaw(weather["temp"]?.GetValue<int>() ?? 0),
                    Fp32.FromRaw(weather["humidity"]?.GetValue<int>() ?? 0));
                _nextWeatherTick = weather["next"]?.GetValue<ulong>() ?? WeatherIntervalTicks;
            }
            if (s["weather_rng"] is JsonObject rng)
            {
                _weatherRng = RngStream.FromState(
                    rng["s0"]?.GetValue<ulong>() ?? 0,
                    rng["s1"]?.GetValue<ulong>() ?? 0);
            }
        }
    }
}
