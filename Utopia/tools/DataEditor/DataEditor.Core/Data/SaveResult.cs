using System.Collections.Generic;
using DataEditor.Core.Validation;

namespace DataEditor.Core.Data
{
    /// <summary>保存/校验结果。</summary>
    public sealed class SaveResult
    {
        public bool Success { get; init; }
        public string? BackupDir { get; init; }
        public string? Error { get; init; }
        public ValidationReport? Report { get; init; }
        public IReadOnlyList<string> WrittenFiles { get; init; } = System.Array.Empty<string>();
        public IReadOnlyList<string> DeletedFiles { get; init; } = System.Array.Empty<string>();

        public static SaveResult Ok(string? backupDir, IReadOnlyList<string> writes,
            IReadOnlyList<string> deletes, ValidationReport? report = null)
        {
            return new SaveResult
            {
                Success = true,
                BackupDir = backupDir,
                WrittenFiles = writes,
                DeletedFiles = deletes,
                Report = report,
            };
        }

        public static SaveResult Fail(string error, ValidationReport? report = null)
        {
            return new SaveResult { Success = false, Error = error, Report = report };
        }
    }
}
