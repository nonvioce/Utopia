namespace DataEditor.Core.Data
{
    /// <summary>保存前的单文件差异。</summary>
    public sealed class FileChange
    {
        public FileChange(string relativePath, string before, string after, bool deleted)
        {
            RelativePath = relativePath;
            Before = before;
            After = after;
            Deleted = deleted;
        }

        public string RelativePath { get; }
        public string Before { get; }
        public string After { get; }
        public bool Deleted { get; }

        public override string ToString() => Deleted ? RelativePath + "  (删除)" : RelativePath;
    }
}
