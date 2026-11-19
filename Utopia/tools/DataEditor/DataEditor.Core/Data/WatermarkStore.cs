using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;

namespace DataEditor.Core.Data
{
    /// <summary>句柄/特殊 ID 高水位持久化；落盘失败不影响当前会话。</summary>
    public sealed class WatermarkStore
    {
        private readonly string? _path;
        private readonly Dictionary<string, long> _values =
            new Dictionary<string, long>(StringComparer.Ordinal);

        private WatermarkStore(string? path)
        {
            _path = path;
        }

        public static WatermarkStore Load(string? path)
        {
            var store = new WatermarkStore(path);
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return store;
            try
            {
                JsonObject obj = JsonIO.ParseObject(File.ReadAllText(path!));
                foreach (KeyValuePair<string, JsonNode?> pair in obj)
                {
                    decimal? dec = JsonIO.ToDecimal(pair.Value);
                    if (dec.HasValue && dec.Value == decimal.Truncate(dec.Value)
                        && dec.Value >= long.MinValue && dec.Value <= long.MaxValue)
                        store._values[pair.Key] = (long)dec.Value;
                    // 单个坏条目跳过,不能让它清空整张水位表(否则会复用已存在句柄)
                }
            }
            catch (Exception)
            {
                // 损坏的水位文件按空处理；下次写入时重建。
            }
            return store;
        }

        public long Get(string key) => _values.TryGetValue(key, out long value) ? value : 0;

        /// <summary>导入失败回滚用:捕获当前水位(含未落盘的会话内值)。</summary>
        public Dictionary<string, long> Capture() =>
            new Dictionary<string, long>(_values, StringComparer.Ordinal);

        /// <summary>导入失败回滚用:恢复到捕获时的水位(best-effort 落盘)。</summary>
        public void Restore(IReadOnlyDictionary<string, long> snapshot)
        {
            _values.Clear();
            foreach (KeyValuePair<string, long> pair in snapshot)
                _values[pair.Key] = pair.Value;
            Save();
        }

        public void Set(string key, long value)
        {
            if (value <= Get(key))
                return;
            _values[key] = value;
            Save();
        }

        public void Save()
        {
            if (string.IsNullOrWhiteSpace(_path))
                return;
            try
            {
                var obj = new JsonObject();
                foreach (KeyValuePair<string, long> pair in _values)
                    obj[pair.Key] = pair.Value;
                Directory.CreateDirectory(Path.GetDirectoryName(_path!)!);
                string temp = _path + ".tmp";
                File.WriteAllText(temp, JsonIO.ToText(obj));
                File.Move(temp, _path!, overwrite: true);
            }
            catch (Exception)
            {
                // 水位持久化是 best-effort；失败时至少本会话仍不回收。
            }
        }
    }
}
