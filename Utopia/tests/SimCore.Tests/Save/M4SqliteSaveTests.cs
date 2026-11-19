using System;
using System.IO;
using System.Text;
using SimCore.Infra;
using SimCore.Save;
using SimCore.Save.Sqlite;
using SimCore.World;
using Xunit;

namespace SimCore.Tests.Save
{
    /// <summary>M4 SQLite 存档后端:槽位读写、组合后端(旧 JSON 兜底)、完整引擎存读档与备份。</summary>
    public class M4SqliteSaveTests
    {
        private static string DataDir()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data"));

        private static string TempRoot()
            => Path.Combine(Path.GetTempPath(), "utopia_m4_sqlite_" + Guid.NewGuid().ToString("N"));

        [Fact]
        public void SQLite后端_写入读取与组合兜底()
        {
            string root = TempRoot();
            try
            {
                var sqlite = new SqliteSaveBackend(root);
                byte[] payload = Encoding.UTF8.GetBytes("{\"version\":2,\"meta\":{\"world_seed\":42}}");
                byte[] region = { 1, 2, 3, 4 };
                sqlite.Write(1, payload, region, 2);
                Assert.True(sqlite.Exists(1));
                Assert.True(File.Exists(Path.Combine(root, "slot1", "meta.db")));

                var read = sqlite.Read(1);
                Assert.NotNull(read);
                Assert.Equal(payload, read!.Value.Payload);
                Assert.Equal(region, read.Value.Region);
                Assert.Equal(2, read.Value.Version);

                var json = new JsonFileBackend(root);
                json.Write(2, payload, Array.Empty<byte>(), 2);
                var composite = new CompositeSaveBackend(sqlite, json);
                Assert.True(composite.Exists(2));
                Assert.Equal(payload, composite.Read(2)!.Value.Payload);

                sqlite.Write(3, payload, Array.Empty<byte>(), 2);
                Assert.Equal(payload, composite.Read(3)!.Value.Payload);

                composite.Delete(1);
                composite.Delete(2);
                Assert.False(sqlite.Exists(1));
                Assert.False(json.Exists(2));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void SQLite后端_引擎存读档与备份()
        {
            string root = TempRoot();
            try
            {
                var backend = new SqliteSaveBackend(root);
                SimEngine a = SimEngine.Create(DataDir(), 20261030, root, backend);
                a.StartNewGame(new Cell(0, 0), new Cell(1, 0));
                Assert.True(a.SaveGame(1));
                Assert.True(File.Exists(Path.Combine(root, "slot1", "meta.db")));
                Assert.False(File.Exists(Path.Combine(root, "slot1", "meta.json")));

                // 第二次保存触发目录备份(SQLite 槽位目录打包)。
                Assert.True(a.SaveGame(1));
                var backups = new DirectoryBackupStore(root);
                Assert.True(backups.Count(1, SaveKind.Manual) >= 1);

                SimEngine b = SimEngine.Create(DataDir(), 20261030, root, backend);
                Assert.True(b.LoadGame(1));
                Assert.True(b.Player.IsValid);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
