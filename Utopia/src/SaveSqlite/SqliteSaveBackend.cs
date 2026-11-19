using System;
using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;
using SimCore.Infra;
using SimCore.Save;

namespace SimCore.Save.Sqlite
{
    /// <summary>
    /// SQLite 存档后端(M4/06 §6.1 的可替换实现):
    /// 每槽位 <c>saves/slotN/meta.db</c>(单表 save:version/checksum/payload)+
    /// <c>saves/slotN/region.rcg</c>(Region 差异字节)。
    ///
    /// <para>校验和与 <see cref="JsonFileBackend"/> 一致:FNV-1a64(core) ^ FNV-1a64(region) ^ version。
    /// 写盘 = 临时 SQLite 文件 + 原子改名;备份仍由 <see cref="DirectoryBackupStore"/> 对槽位目录打包。</para>
    /// </summary>
    public sealed class SqliteSaveBackend : ISaveBackend
    {
        private readonly string _saveRoot;

        public SqliteSaveBackend(string saveRoot)
        {
            _saveRoot = saveRoot;
        }

        private string SlotDir(int slot) => Path.Combine(_saveRoot, $"slot{slot}");
        private string DbPath(int slot) => Path.Combine(SlotDir(slot), "meta.db");
        private string RegionPath(int slot) => Path.Combine(SlotDir(slot), "region.rcg");

        public void Write(int slot, byte[] payload, byte[] regionPayload, int version)
        {
            string dir = SlotDir(slot);
            Directory.CreateDirectory(dir);
            string db = DbPath(slot);
            string tmp = db + ".tmp";
            if (File.Exists(tmp)) File.Delete(tmp);

            ulong checksum = Fnv1a64(payload) ^ Fnv1a64(regionPayload) ^ (ulong)version;
            var csb = new SqliteConnectionStringBuilder
            {
                DataSource = tmp,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false,
            };
            using (var conn = new SqliteConnection(csb.ToString()))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText =
                        "CREATE TABLE IF NOT EXISTS save (" +
                        "version INTEGER NOT NULL, checksum TEXT NOT NULL, payload BLOB NOT NULL);";
                    cmd.ExecuteNonQuery();
                }
                using (var tx = conn.BeginTransaction())
                {
                    using (var del = conn.CreateCommand())
                    {
                        del.Transaction = tx;
                        del.CommandText = "DELETE FROM save;";
                        del.ExecuteNonQuery();
                    }
                    using (var ins = conn.CreateCommand())
                    {
                        ins.Transaction = tx;
                        ins.CommandText = "INSERT INTO save(version, checksum, payload) VALUES ($v, $c, $p);";
                        ins.Parameters.AddWithValue("$v", version);
                        ins.Parameters.AddWithValue("$c", checksum.ToString("X16", CultureInfo.InvariantCulture));
                        ins.Parameters.AddWithValue("$p", payload);
                        ins.ExecuteNonQuery();
                    }
                    tx.Commit();
                }
            }

            if (File.Exists(db)) File.Replace(tmp, db, null);
            else File.Move(tmp, db);
            WriteAtomic(RegionPath(slot), regionPayload);
        }

        public (byte[] Payload, byte[] Region, int Version)? Read(int slot)
        {
            string db = DbPath(slot);
            if (!File.Exists(db)) return null;
            try
            {
                var csb = new SqliteConnectionStringBuilder
                {
                    DataSource = db,
                    Mode = SqliteOpenMode.ReadOnly,
                    Pooling = false,
                };
                using var conn = new SqliteConnection(csb.ToString());
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT version, checksum, payload FROM save LIMIT 1;";
                using SqliteDataReader reader = cmd.ExecuteReader();
                if (!reader.Read()) return null;
                int version = reader.GetInt32(0);
                string checksumText = reader.GetString(1);
                byte[] payload = (byte[])reader.GetValue(2);
                byte[] region = File.Exists(RegionPath(slot))
                    ? File.ReadAllBytes(RegionPath(slot))
                    : Array.Empty<byte>();
                ulong expected = Convert.ToUInt64(checksumText, 16);
                ulong actual = Fnv1a64(payload) ^ Fnv1a64(region) ^ (ulong)version;
                if (expected != actual) return null; // 上层回退备份
                return (payload, region, version);
            }
            catch (Exception ex) when (ex is SqliteException or FormatException or OverflowException
                or InvalidCastException or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                return null;
            }
        }

        public bool Exists(int slot) => File.Exists(DbPath(slot));

        public void Delete(int slot)
        {
            try
            {
                if (File.Exists(DbPath(slot))) File.Delete(DbPath(slot));
                if (File.Exists(RegionPath(slot))) File.Delete(RegionPath(slot));
                if (File.Exists(DbPath(slot) + "-wal")) File.Delete(DbPath(slot) + "-wal");
                if (File.Exists(DbPath(slot) + "-shm")) File.Delete(DbPath(slot) + "-shm");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SimLog.Warn($"删除 SQLite 存档失败(slot {slot}):{ex.Message}");
            }
        }

        private static void WriteAtomic(string path, byte[] data)
        {
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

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
}
