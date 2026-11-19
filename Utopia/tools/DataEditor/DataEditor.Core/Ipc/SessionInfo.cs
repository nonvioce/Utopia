using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DataEditor.Core.Ipc
{
    /// <summary>GUI 写出的会话信息；MCP 进程用它连接命名管道。</summary>
    public sealed class SessionInfo
    {
        public string PipeName { get; set; } = string.Empty;
        public string Token { get; set; } = string.Empty;
        public int Pid { get; set; }
        public string DataRoot { get; set; } = string.Empty;
        public string StartedUtc { get; set; } = string.Empty;

        public static SessionInfo Create(string pipeName, string dataRoot)
        {
            return new SessionInfo
            {
                PipeName = pipeName,
                Token = NewToken(),
                Pid = Environment.ProcessId,
                DataRoot = dataRoot,
                StartedUtc = DateTime.UtcNow.ToString("O"),
            };
        }

        public static string NewToken()
        {
            byte[] bytes = RandomNumberGenerator.GetBytes(32);
            return Convert.ToBase64String(bytes).Replace("+", "-").Replace("/", "_").TrimEnd('=');
        }

        public bool IsGuiAlive()
        {
            try
            {
                using Process process = Process.GetProcessById(Pid);
                return !process.HasExited;
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }

    /// <summary>%LOCALAPPDATA%/UtopiaDataEditor/session.json（Linux 为 XDG state）。</summary>
    public static class SessionFile
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };

        public static string StateDirectory
        {
            get
            {
                string? overrideDir = Environment.GetEnvironmentVariable("UTOPIA_DATAEDITOR_STATE_DIR");
                if (!string.IsNullOrWhiteSpace(overrideDir))
                    return Path.GetFullPath(overrideDir!);
                string baseDir;
                if (OperatingSystem.IsWindows())
                {
                    baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                }
                else
                {
                    string? xdg = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
                    baseDir = string.IsNullOrWhiteSpace(xdg)
                        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state")
                        : xdg!;
                }
                return Path.Combine(baseDir, "UtopiaDataEditor");
            }
        }

        public static string FilePath => Path.Combine(StateDirectory, "session.json");
        public static string LockPath => Path.Combine(StateDirectory, "editor.lock");

        public static void EnsureDirectory()
        {
            Directory.CreateDirectory(StateDirectory);
            if (!OperatingSystem.IsWindows())
            {
                try { File.SetUnixFileMode(StateDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
                catch (IOException) { }
            }
        }

        public static void Write(SessionInfo info)
        {
            EnsureDirectory();
            string json = JsonSerializer.Serialize(info, JsonOptions);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            File.Move(temp, FilePath, overwrite: true);
            if (!OperatingSystem.IsWindows())
            {
                try { File.SetUnixFileMode(FilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
                catch (IOException) { }
            }
        }

        public static SessionInfo? Read()
        {
            try
            {
                if (!File.Exists(FilePath))
                    return null;
                return JsonSerializer.Deserialize<SessionInfo>(File.ReadAllText(FilePath), JsonOptions);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static void Delete()
        {
            try { if (File.Exists(FilePath)) File.Delete(FilePath); }
            catch (IOException) { }
        }
    }

    /// <summary>同一时间只允许一个 GUI 写者。</summary>
    public sealed class SingleInstanceLock : IDisposable
    {
        private readonly FileStream _stream;
        private bool _disposed;

        private SingleInstanceLock(FileStream stream)
        {
            _stream = stream;
        }

        public static SingleInstanceLock? TryAcquire()
        {
            try
            {
                SessionFile.EnsureDirectory();
                var stream = new FileStream(SessionFile.LockPath, FileMode.OpenOrCreate,
                    FileAccess.ReadWrite, FileShare.None);
                return new SingleInstanceLock(stream);
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            // 不删除锁文件:Unix 上 unlink 后另一个实例可创建新文件并同时持锁。
            _stream.Dispose();
        }
    }
}
