using System;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using SimCore.Save;
using Xunit;

namespace SimCore.Tests.Save
{
    /// <summary>M7/S：schema v4 起旧档不兼容，必须明确拒绝。</summary>
    public sealed class M7SaveVersionTests
    {
        private static string TempRoot()
            => Path.Combine(Path.GetTempPath(), "utopia_m7_save_" + Guid.NewGuid().ToString("N"));

        [Fact]
        public void 旧档v2_拒绝加载()
        {
            string root = TempRoot();
            try
            {
                var backend = new JsonFileBackend(root);
                var v2 = new JsonObject
                {
                    ["version"] = 2,
                    ["entities"] = new JsonObject { ["list"] = new JsonArray() },
                };
                byte[] core = Encoding.UTF8.GetBytes(v2.ToJsonString());
                backend.Write(1, core, Array.Empty<byte>(), 2);

                var system = new SaveSystem(backend, new DirectoryBackupStore(root));
                Assert.False(system.TryRead(1, out _));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void 旧档v3_拒绝加载()
        {
            string root = TempRoot();
            try
            {
                var backend = new JsonFileBackend(root);
                var v3 = new JsonObject
                {
                    ["version"] = 3,
                    ["entities"] = new JsonObject { ["list"] = new JsonArray() },
                };
                byte[] core = Encoding.UTF8.GetBytes(v3.ToJsonString());
                backend.Write(1, core, Array.Empty<byte>(), 3);
                var system = new SaveSystem(backend, new DirectoryBackupStore(root));
                Assert.False(system.TryRead(1, out _));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void 新档_写入schema_v4()
        {
            string root = TempRoot();
            try
            {
                var backend = new JsonFileBackend(root);
                var system = new SaveSystem(backend);
                Assert.True(system.Save(1));
                Assert.NotNull(backend.Read(1));
                Assert.Equal(4, backend.Read(1)!.Value.Version);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
