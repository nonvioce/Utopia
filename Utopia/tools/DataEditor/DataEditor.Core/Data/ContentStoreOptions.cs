using System;
using System.IO;

namespace DataEditor.Core.Data
{
    /// <summary>ContentStore 的路径与只读设置。</summary>
    public sealed class ContentStoreOptions
    {
        public string DataRoot { get; set; } = string.Empty;
        public string SchemaPath { get; set; } = string.Empty;
        public string? BackupRoot { get; set; }
        public string? LocalizationRoot { get; set; }

        /// <summary>句柄/特殊 ID 高水位持久化文件；默认在 tools/DataEditor/.state。</summary>
        public string? HandleWatermarkPath { get; set; }
        public bool ReadOnly { get; set; }

        /// <summary>测试/迁移期可跳过 SimCore 校验；正常运行必须为 false。</summary>
        public bool SkipSimValidation { get; set; }

        public static ContentStoreOptions Create(string dataRoot, string schemaPath, bool readOnly = false)
        {
            string fullData = Path.GetFullPath(dataRoot);
            string? backup = null;
            if (!readOnly)
                backup = Path.Combine(Path.GetDirectoryName(fullData) ?? fullData, "tools", "DataEditor", ".backups");
            string? skipEnv = Environment.GetEnvironmentVariable("UTOPIA_DATAEDITOR_SKIP_SIM_VALIDATION");
            return new ContentStoreOptions
            {
                DataRoot = fullData,
                SchemaPath = Path.GetFullPath(schemaPath),
                BackupRoot = backup,
                LocalizationRoot = Path.Combine(Path.GetDirectoryName(fullData) ?? fullData, "assets", "lang"),
                HandleWatermarkPath = Path.Combine(Path.GetDirectoryName(fullData) ?? fullData,
                    "tools", "DataEditor", ".state", "watermarks.json"),
                ReadOnly = readOnly,
                SkipSimValidation = string.Equals(skipEnv, "1", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(skipEnv, "true", StringComparison.OrdinalIgnoreCase),
            };
        }

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(DataRoot))
                throw new ArgumentException("DataRoot 不能为空");
            if (!Directory.Exists(DataRoot))
                throw new DirectoryNotFoundException("数据目录不存在: " + DataRoot);
            if (string.IsNullOrWhiteSpace(SchemaPath))
                throw new ArgumentException("SchemaPath 不能为空");
            if (!File.Exists(SchemaPath))
                throw new FileNotFoundException("Schema 不存在: " + SchemaPath);
        }
    }
}
