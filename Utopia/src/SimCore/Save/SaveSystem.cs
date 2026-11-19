using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SimCore.Infra;

namespace SimCore.Save
{
    /// <summary>
    /// 存档写出视图(06 §6.9):各域模块经此向存档包写入本模块的分节(JSON 文档)。
    /// 域模块只提供序列化描述,不接触 IO(架构 5.5 数据所有权)。
    /// </summary>
    public sealed class SaveWriter
    {
        /// <summary>根文档对象(域模块写入各自命名的分节)。</summary>
        public JsonObject Root { get; } = new JsonObject();

        /// <summary>取/建某域的分节对象(如 "entities"/"inventory")。</summary>
        public JsonObject Section(string name)
        {
            if (Root[name] is not JsonObject section)
            {
                section = new JsonObject();
                Root[name] = section;
            }
            return section;
        }
    }

    /// <summary>
    /// 存档读取视图(06 §6.9):读档时域模块按分节名取回自己的数据并重建内存状态。
    /// 分节缺失 = 该域为空态(新表兼容旧档的迁移语义)。
    /// </summary>
    public sealed class SaveReader
    {
        /// <summary>根文档对象。</summary>
        public JsonObject Root { get; }

        /// <summary>schema 版本号(0 = 未知)。</summary>
        public int Version { get; }

        public SaveReader(JsonObject root)
        {
            Root = root;
            Version = root["version"]?.GetValue<int>() ?? 0;
        }

        /// <summary>取分节(缺失返回 null)。</summary>
        public JsonObject? Section(string name) => Root[name] as JsonObject;
    }

    /// <summary>
    /// 存档源接口(06 §6.9):各域模块实现——WriteSave 输出本模块序列化描述,
    /// LoadSave 从描述重建内存状态。存档由 SaveSystem 统一调度。
    /// </summary>
    public interface ISaveSource
    {
        /// <summary>写出本模块状态(写入 <see cref="SaveWriter.Root"/> 的独立分节)。</summary>
        void WriteSave(SaveWriter w);

        /// <summary>读回本模块状态(分节缺失 = 空态;版本差异由各域自行兼容)。</summary>
        void LoadSave(SaveReader r);
    }

    /// <summary>
    /// 存档后端接口(06 §6.3;ADR-0007 的落地抽象):SQLite 后端(06 DDL)与内置
    /// JSON 文件后端共用同一入口。SimCore 内置 <see cref="JsonFileBackend"/>
    /// (零第三方依赖,ADR-0010);Game.dll 宿主可换 SQLite 实现(Microsoft.Data.Sqlite)。
    /// </summary>
    public interface ISaveBackend
    {
        /// <summary>写存档槽(原子性由后端保证:临时文件 + 改名)。</summary>
        void Write(int slot, byte[] payload, byte[] regionPayload, int version);

        /// <summary>读存档槽(返回 null = 槽不存在)。</summary>
        (byte[] Payload, byte[] Region, int Version)? Read(int slot);

        /// <summary>槽是否存在。</summary>
        bool Exists(int slot);

        /// <summary>删除槽位数据(保留备份供恢复)。</summary>
        void Delete(int slot);
    }

    /// <summary>
    /// JSON 文件后端(零依赖,06 §6.3 的 SQLite 替代开发后端):
    /// <c>saves/&lt;slot&gt;/meta.json</c>(结构化状态,含 checksum)+
    /// <c>saves/&lt;slot&gt;/region.rcg</c>(地形差异,zlib 压缩)。
    /// 写盘 = 临时文件 + File.Replace(原子改名);校验和失败读档返回 null(上层回退备份)。
    /// 生产环境换 SQLite 后端时格式契约不变(06 DDL 为权威)。
    /// </summary>
    public sealed class JsonFileBackend : ISaveBackend
    {
        private readonly string _saveRoot;

        public JsonFileBackend(string saveRoot)
        {
            _saveRoot = saveRoot;
        }

        private string SlotDir(int slot) => Path.Combine(_saveRoot, $"slot{slot}");
        private static string MetaPath(string dir) => Path.Combine(dir, "meta.json");
        private static string RegionPath(string dir) => Path.Combine(dir, "region.rcg");

        public void Write(int slot, byte[] payload, byte[] regionPayload, int version)
        {
            string dir = SlotDir(slot);
            Directory.CreateDirectory(dir);

            // 校验和:FNV-1a 64(零依赖;SQLite 后端用同一摘要算法保持跨后端一致)
            ulong checksum = Fnv1a64(payload) ^ Fnv1a64(regionPayload) ^ (ulong)version;
            using (var doc = JsonDocument.Parse(payload))
            {
                var root = JsonNode.Parse(doc.RootElement.GetRawText())!.AsObject();
                root["checksum"] = checksum.ToString("X16");
                WriteAtomic(MetaPath(dir), Encoding.UTF8.GetBytes(root.ToJsonString()));
            }
            WriteAtomic(RegionPath(dir), regionPayload);
        }

        public (byte[] Payload, byte[] Region, int Version)? Read(int slot)
        {
            string dir = SlotDir(slot);
            string meta = MetaPath(dir);
            if (!File.Exists(meta)) return null;
            byte[] payload;
            try
            {
                payload = File.ReadAllBytes(meta);
                using var doc = JsonDocument.Parse(payload);
                JsonObject root = JsonNode.Parse(doc.RootElement.GetRawText())!.AsObject();
                int version = root["version"]?.GetValue<int>() ?? 0;
                ulong checksum = Convert.ToUInt64(root["checksum"]?.GetValue<string>() ?? "0", 16);
                root.Remove("checksum");
                byte[] core = Encoding.UTF8.GetBytes(root.ToJsonString());
                byte[] region = File.Exists(RegionPath(dir)) ? File.ReadAllBytes(RegionPath(dir)) : Array.Empty<byte>();
                if (checksum != (Fnv1a64(core) ^ Fnv1a64(region) ^ (ulong)version))
                    return null; // 校验失败:上层回退备份(06 §6.6)
                return (core, region, version);
            }
            catch (Exception ex) when (ex is JsonException or FormatException or IOException
                or UnauthorizedAccessException or InvalidOperationException)
            {
                return null; // 损坏/不可读:上层回退备份(06 §6.6)
            }
        }

        public bool Exists(int slot) => File.Exists(MetaPath(SlotDir(slot)));

        public void Delete(int slot)
        {
            string dir = SlotDir(slot);
            try
            {
                if (File.Exists(MetaPath(dir))) File.Delete(MetaPath(dir));
                if (File.Exists(RegionPath(dir))) File.Delete(RegionPath(dir));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SimLog.Warn($"删除存档失败(slot {slot}):{ex.Message}");
            }
        }

        private static void WriteAtomic(string path, byte[] data)
        {
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        /// <summary>FNV-1a 64 校验和(存档完整性,零依赖)。</summary>
        private static ulong Fnv1a64(ReadOnlySpan<byte> data)
        {
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < data.Length; i++)
            {
                hash ^= data[i];
                hash *= 1099511628211UL;
            }
            return hash;
        }
    }

    /// <summary>存档类型(06 §6.7 备份轮转:自动 5 / 手动 3 / 升级 1)。</summary>
    public enum SaveKind
    {
        /// <summary>手动存档。</summary>
        Manual = 0,
        /// <summary>自动存档(每游戏日)。</summary>
        Auto = 1,
        /// <summary>迁移前强制备份。</summary>
        Upgrade = 2,
    }

    /// <summary>
    /// 备份存储(06 §6.7):存档前把旧槽位内容整包 zip,N 份轮转;读档失败时回退最近备份。
    /// 实现须保证备份创建失败不阻断主存档流程(由 SaveSystem 捕获并记日志)。
    /// </summary>
    public interface IBackupStore
    {
        /// <summary>备份槽位当前内容(槽不存在 = 空操作)。</summary>
        void Create(int slot, SaveKind kind, int version);

        /// <summary>回退最近一份备份到槽位目录(成功返回 true)。</summary>
        bool RestoreLatest(int slot);

        /// <summary>指定类型备份数量(测试/诊断)。</summary>
        int Count(int slot, SaveKind kind);
    }

    /// <summary>
    /// 目录备份实现(零第三方;System.IO.Compression.ZipFile):<c>saves/backups/</c> 下
    /// <c>{序号:D10}_{kind}_{slot}_v{version}.zip</c>。序号保证排序 = 时间序(避免 DateTime,
    /// SimCore 禁用环境时间 API)。轮转:Auto 保留 5 / Manual 3 / Upgrade 1(每槽位)。
    /// </summary>
    public sealed class DirectoryBackupStore : IBackupStore
    {
        /// <summary>各类型保留份数(06 §6.7)。</summary>
        public static readonly int[] KeepCounts = { 3, 5, 1 }; // Manual/Auto/Upgrade

        private readonly string _saveRoot;
        private readonly string _backupDir;

        public DirectoryBackupStore(string saveRoot)
        {
            _saveRoot = saveRoot;
            _backupDir = Path.Combine(saveRoot, "backups");
        }

        private string SlotDir(int slot) => Path.Combine(_saveRoot, $"slot{slot}");

        public void Create(int slot, SaveKind kind, int version)
        {
            string dir = SlotDir(slot);
            if (!Directory.Exists(dir) || Directory.GetFiles(dir).Length == 0) return;
            Directory.CreateDirectory(_backupDir);

            int seq = NextSequence();
            string name = $"{seq:D10}_{(int)kind}_{slot}_v{version}.zip";
            string path = Path.Combine(_backupDir, name);
            string tmp = path + ".tmp";
            if (File.Exists(tmp)) File.Delete(tmp);
            ZipFile.CreateFromDirectory(dir, tmp, CompressionLevel.Fastest, includeBaseDirectory: false);
            File.Move(tmp, path);
            Rotate(slot, kind);
        }

        public bool RestoreLatest(int slot)
        {
            if (!Directory.Exists(_backupDir)) return false;
            string[] files = Directory.GetFiles(_backupDir, $"*_{slot}_v*.zip");
            if (files.Length == 0) return false;
            Array.Sort(files, StringComparer.Ordinal); // 序号前缀 → 时间序
            string latest = files[files.Length - 1];

            string dir = SlotDir(slot);
            try
            {
                Directory.CreateDirectory(dir);
                ZipFile.ExtractToDirectory(latest, dir, overwriteFiles: true);
                SimLog.Warn($"存档槽 {slot} 校验失败,已回退备份 {Path.GetFileName(latest)}");
                return true;
            }
            catch (Exception ex)
            {
                SimLog.Error($"备份回退失败(slot {slot}):{ex.Message}");
                return false;
            }
        }

        public int Count(int slot, SaveKind kind)
        {
            if (!Directory.Exists(_backupDir)) return 0;
            return Directory.GetFiles(_backupDir, $"*_{(int)kind}_{slot}_v*.zip").Length;
        }

        private int NextSequence()
        {
            int max = 0;
            if (!Directory.Exists(_backupDir)) return 1;
            foreach (string file in Directory.GetFiles(_backupDir, "*.zip"))
            {
                string name = Path.GetFileName(file);
                int underscore = name.IndexOf('_');
                if (underscore <= 0) continue;
                if (int.TryParse(name.AsSpan(0, underscore), out int seq) && seq > max) max = seq;
            }
            return max + 1;
        }

        private void Rotate(int slot, SaveKind kind)
        {
            int keep = KeepCounts[(int)kind];
            string[] files = Directory.GetFiles(_backupDir, $"*_{(int)kind}_{slot}_v*.zip");
            if (files.Length <= keep) return;
            Array.Sort(files, StringComparer.Ordinal);
            for (int i = 0; i < files.Length - keep; i++)
            {
                try { File.Delete(files[i]); }
                catch (IOException ex) { SimLog.Warn($"清理旧备份失败:{ex.Message}"); }
            }
        }
    }

    /// <summary>
    /// 存档迁移步骤(06 §6.8):链式逐级执行;只做确定性 JSON 变换,不接触 IO。
    /// </summary>
    public interface ISaveMigration
    {
        /// <summary>源 schema 版本。</summary>
        int FromVersion { get; }

        /// <summary>原地升级 root(调用方保证 root["version"] == FromVersion)。</summary>
        void Apply(JsonObject root);
    }

    /// <summary>v1 → v2(M1):实体分节从"进度补丁"升级为"完整实体";旧条目移到 legacy_list。</summary>
    public sealed class MigrationV1ToV2 : ISaveMigration
    {
        public int FromVersion => 1;

        public void Apply(JsonObject root)
        {
            if (root["entities"] is JsonObject entities && entities["list"] is JsonArray oldList)
            {
                var legacy = new JsonArray();
                foreach (JsonNode? node in oldList) legacy.Add(node?.DeepClone());
                entities["list"] = new JsonArray();
                entities["legacy_list"] = legacy;
            }
            // v1 只存实体进度,缺种族/位置/需求,无法重建可玩状态:
            // 迁移保留数据供人工导出,但 LoadGame 明确拒绝,绝不静默载入空世界。
            root["legacy_incomplete"] = true;
            root["version"] = 2;
        }
    }

    /// <summary>
    /// SaveSystem(06 §6.9):存档调度——唯一接触 IO 的模块(经 ISaveBackend)。
    ///
    /// <para><b>流程</b>(06 §6.5/6.6):Save = 各域 ISaveSource.WriteSave 汇总 → 备份轮转 →
    /// 后端原子写盘(校验和);Load = 后端读回 + 校验 → 迁移链 → 各域 LoadSave 重建。
    /// 校验失败自动回退最近备份(06 §6.7)。存档槽位 5 个(架构 8.2)。</para>
    ///
    /// <para><b>SDF/方向进度不入存档</b>(06 §6.2):衍生数据,读档重算。</para>
    /// </summary>
    /// <summary>存档槽摘要(表现层存档界面用;只读 meta,不应用存档)。</summary>
    public readonly struct SaveSlotInfo
    {
        public readonly bool Exists;
        public readonly bool Valid;
        public readonly ulong Seed;
        public readonly ulong Tick;
        public readonly int Version;
        /// <summary>难度 ID 字符串(旧档缺字段 = 空)。</summary>
        public readonly string Difficulty;

        public SaveSlotInfo(bool exists, bool valid, ulong seed, ulong tick, int version, string difficulty = "")
        {
            Exists = exists;
            Valid = valid;
            Seed = seed;
            Tick = tick;
            Version = version;
            Difficulty = difficulty;
        }
    }

    public sealed class SaveSystem
    {
        /// <summary>存档 schema 版本(user_version 语义,06 §6.8 迁移链依据)。v4 起旧档不兼容(S 批统一技能句柄)。</summary>
        public const int SchemaVersion = 4;

        /// <summary>存档槽位上限(架构 8.2 已确认)。</summary>
        public const int MaxSlots = 5;

        private readonly ISaveBackend _backend;
        private readonly IBackupStore? _backups;
        private readonly List<ISaveSource> _sources = new List<ISaveSource>(16);
        private readonly List<ISaveMigration> _migrations = new List<ISaveMigration>();

        public SaveSystem(ISaveBackend backend, IBackupStore? backups = null)
        {
            _backend = backend;
            _backups = backups;
        }

        /// <summary>注册域模块存档源(SimEngine 装配时按固定序注册)。</summary>
        public void Register(ISaveSource source) => _sources.Add(source);

        /// <summary>
        /// 存档(06 §6.5):各域汇总 → 旧档备份轮转 → 版本/校验和 → 后端写盘。成功返回 true。
        /// </summary>
        public bool Save(int slot, SaveKind kind = SaveKind.Manual)
        {
            if (slot < 1 || slot > MaxSlots) return false;
            try
            {
                var writer = new SaveWriter();
                writer.Root["version"] = SchemaVersion;
                for (int i = 0; i < _sources.Count; i++)
                    _sources[i].WriteSave(writer);

                if (_backend.Exists(slot) && _backups != null)
                {
                    try { _backups.Create(slot, kind, SchemaVersion); }
                    catch (Exception ex) { SimLog.Warn($"备份失败(继续存档):{ex.Message}"); }
                }

                byte[] core = Encoding.UTF8.GetBytes(writer.Root.ToJsonString());
                byte[] region = Array.Empty<byte>(); // Region 差异由 WorldCore 分节承载(第一版:合并入 meta)
                _backend.Write(slot, core, region, SchemaVersion);
                return true;
            }
            catch (Exception ex)
            {
                SimLog.Error($"存档失败(slot {slot}):{ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 读档(06 §6.6):读回 → 版本迁移 → 各域重建。校验失败自动回退备份后重试一次。
        /// 调用方须在 Apply 前重置引擎状态(SimEngine.LoadGame 负责)。
        /// </summary>
        public bool Load(int slot)
        {
            if (!TryRead(slot, out SaveReader reader)) return false;
            return Apply(reader);
        }

        /// <summary>
        /// 读取并校验(含迁移链);失败时回退最近备份并重试一次。
        /// 返回的 reader 尚未应用到域模块——由调用方决定重置时机。
        /// </summary>
        public bool TryRead(int slot, out SaveReader reader)
        {
            reader = null!;
            if (slot < 1 || slot > MaxSlots) return false;

            (byte[] Payload, byte[] Region, int Version)? read;
            try
            {
                read = ReadWithFallback(slot);
            }
            catch (Exception ex)
            {
                SimLog.Error($"读档失败(slot {slot}):{ex.Message}");
                return false;
            }
            if (read == null) return false;

            try
            {
                JsonObject root = ParseRoot(read.Value.Payload);
                int version = root["version"]?.GetValue<int>() ?? 0;
                if (version > SchemaVersion)
                {
                    SimLog.Error($"读档拒绝:存档版本 {version} 高于运行版本 {SchemaVersion}");
                    return false;
                }
                if (version < SchemaVersion)
                {
                    SimLog.Error($"读档拒绝:旧存档不兼容(schema v{version} < v{SchemaVersion}),请新开");
                    return false;
                }
                reader = new SaveReader(root);
                return true;
            }
            catch (Exception ex)
            {
                SimLog.Error($"读档失败(slot {slot}):{ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 捕获当前内存状态为 SaveReader(M1:读档应用失败时回滚内存中的当前游戏,不落盘)。
        /// 调用方须在 ResetForLoad 之前调用。
        /// </summary>
        public SaveReader CaptureSnapshot()
        {
            var writer = new SaveWriter();
            writer.Root["version"] = SchemaVersion;
            for (int i = 0; i < _sources.Count; i++)
                _sources[i].WriteSave(writer);
            return new SaveReader(writer.Root);
        }

        /// <summary>应用已校验的存档到各域(顺序 = 注册顺序)。</summary>
        public bool Apply(SaveReader reader)
        {
            for (int i = 0; i < _sources.Count; i++)
            {
                try
                {
                    _sources[i].LoadSave(reader);
                }
                catch (Exception ex)
                {
                    SimLog.Error($"读档应用失败({_sources[i].GetType().Name}):{ex.Message}");
                    return false;
                }
            }
            return true;
        }

        /// <summary>槽是否存在。</summary>
        public bool Exists(int slot) => _backend.Exists(slot);

        /// <summary>删除槽位(保留备份);槽不存在或非法返回 false。</summary>
        public bool Delete(int slot)
        {
            if (slot < 1 || slot > MaxSlots || !_backend.Exists(slot)) return false;
            _backend.Delete(slot);
            return !_backend.Exists(slot);
        }

        /// <summary>读取槽位摘要(种子/进度/版本;校验和不通过标记 Valid=false)。</summary>
        public SaveSlotInfo GetSlotInfo(int slot)
        {
            if (slot < 1 || slot > MaxSlots || !_backend.Exists(slot))
                return new SaveSlotInfo(false, false, 0, 0, 0);
            (byte[] Payload, byte[] Region, int Version)? read;
            try
            {
                read = _backend.Read(slot);
            }
            catch (Exception ex)
            {
                SimLog.Warn($"读取存档槽信息失败(slot {slot}):{ex.Message}");
                return new SaveSlotInfo(true, false, 0, 0, 0);
            }
            if (read == null) return new SaveSlotInfo(true, false, 0, 0, 0);
            try
            {
                JsonObject root = ParseRoot(read.Value.Payload);
                JsonObject? meta = root["meta"] as JsonObject;
                return new SaveSlotInfo(true, true,
                    meta?["world_seed"]?.GetValue<ulong>() ?? 0,
                    meta?["tick"]?.GetValue<ulong>() ?? 0,
                    root["version"]?.GetValue<int>() ?? read.Value.Version,
                    meta?["difficulty"]?.GetValue<string>() ?? "");
            }
            catch (Exception)
            {
                return new SaveSlotInfo(true, false, 0, 0, 0);
            }
        }

        /// <summary>回退最近备份到槽位(坏档恢复;无备份返回 false)。</summary>
        public bool RestoreLatestBackup(int slot) => _backups != null && _backups.RestoreLatest(slot);

        /// <summary>
        /// 读取存档中的世界种子(v2 meta;不迁移、不应用)。表现层据此用正确种子重建引擎后读档。
        /// 失败/旧档无 meta → 返回 false。
        /// </summary>
        public bool TryGetWorldSeed(int slot, out ulong seed)
        {
            seed = 0;
            if (slot < 1 || slot > MaxSlots) return false;
            try
            {
                (byte[] Payload, byte[] Region, int Version)? read = ReadWithFallback(slot);
                if (read == null) return false;
                JsonObject root = ParseRoot(read.Value.Payload);
                if (root["meta"] is not JsonObject meta) return false;
                seed = meta["world_seed"]?.GetValue<ulong>() ?? 0;
                return seed != 0;
            }
            catch (Exception ex)
            {
                SimLog.Warn($"读取存档种子失败(slot {slot}):{ex.Message}");
                return false;
            }
        }

        private (byte[] Payload, byte[] Region, int Version)? ReadWithFallback(int slot)
        {
            (byte[] Payload, byte[] Region, int Version)? read = _backend.Read(slot);
            if (read != null) return read;
            // 后端 Read 对"槽不存在"和"校验失败"都返回 null:槽已删除时不能把备份复活。
            if (!_backend.Exists(slot)) return null;
            if (_backups == null) return null;
            if (!_backups.RestoreLatest(slot)) return null;
            return _backend.Read(slot); // 回退后重试一次
        }

        private ISaveMigration? FindMigration(int fromVersion)
        {
            for (int i = 0; i < _migrations.Count; i++)
                if (_migrations[i].FromVersion == fromVersion) return _migrations[i];
            return null;
        }

        private static JsonObject ParseRoot(byte[] payload)
        {
            using JsonDocument doc = JsonDocument.Parse(payload);
            return JsonNode.Parse(doc.RootElement.GetRawText())!.AsObject();
        }
    }

    /// <summary>
    /// Region 差异编解码(06 §6.4 的 JSON 简化形态:zlib 压缩的覆盖格映射;
    /// 生产 SQLite 后端按 .rcg 二进制格式实现,压缩/校验语义一致)。
    /// </summary>
    public static class RegionCodec
    {
        /// <summary>编码:区块 → (格键 → 方块 ID) 差异表 → zlib 字节。</summary>
        public static byte[] Encode(IReadOnlyDictionary<ChunkPos, Dictionary<long, ushort>> overrides)
        {
            var obj = new JsonObject();
            foreach (KeyValuePair<ChunkPos, Dictionary<long, ushort>> kv in overrides)
            {
                var chunkObj = new JsonObject();
                foreach (KeyValuePair<long, ushort> cell in kv.Value)
                    chunkObj[cell.Key.ToString()] = cell.Value;
                obj[$"{kv.Key.X},{kv.Key.Y}"] = chunkObj;
            }
            byte[] json = Encoding.UTF8.GetBytes(obj.ToJsonString());
            using var ms = new MemoryStream();
            using (var zlib = new ZLibStream(ms, CompressionLevel.Fastest, leaveOpen: true))
                zlib.Write(json, 0, json.Length);
            return ms.ToArray();
        }

        /// <summary>解码:zlib 字节 → 差异表。</summary>
        public static Dictionary<ChunkPos, Dictionary<long, ushort>> Decode(ReadOnlySpan<byte> data)
        {
            var result = new Dictionary<ChunkPos, Dictionary<long, ushort>>();
            if (data.Length == 0) return result;
            using var input = new MemoryStream(data.ToArray());
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            zlib.CopyTo(output);
            using JsonDocument doc = JsonDocument.Parse(output.ToArray());
            foreach (JsonProperty chunk in doc.RootElement.EnumerateObject())
            {
                string[] xy = chunk.Name.Split(',');
                if (xy.Length != 2) continue;
                var cp = new ChunkPos(int.Parse(xy[0]), int.Parse(xy[1]));
                var map = new Dictionary<long, ushort>();
                foreach (JsonProperty cell in chunk.Value.EnumerateObject())
                    map[long.Parse(cell.Name)] = (ushort)cell.Value.GetInt32();
                result[cp] = map;
            }
            return result;
        }
    }
}
