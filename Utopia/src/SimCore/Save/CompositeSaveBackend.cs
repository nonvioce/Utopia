using System;

namespace SimCore.Save
{
    /// <summary>
    /// 组合后端(M4):写入主后端(SQLite),读取时主后端优先、旧 JSON 后端兜底。
    /// 用于从 JSON 目录后端平滑迁移到 SQLite,同时保留旧存档可读。
    /// </summary>
    public sealed class CompositeSaveBackend : ISaveBackend
    {
        private readonly ISaveBackend _primary;
        private readonly ISaveBackend _fallback;

        public CompositeSaveBackend(ISaveBackend primary, ISaveBackend fallback)
        {
            _primary = primary;
            _fallback = fallback;
        }

        public void Write(int slot, byte[] payload, byte[] regionPayload, int version)
            => _primary.Write(slot, payload, regionPayload, version);

        public (byte[] Payload, byte[] Region, int Version)? Read(int slot)
        {
            var read = _primary.Read(slot);
            return read ?? _fallback.Read(slot);
        }

        public bool Exists(int slot) => _primary.Exists(slot) || _fallback.Exists(slot);

        public void Delete(int slot)
        {
            _primary.Delete(slot);
            _fallback.Delete(slot);
        }
    }
}
