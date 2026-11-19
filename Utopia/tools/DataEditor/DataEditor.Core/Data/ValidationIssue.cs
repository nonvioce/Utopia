using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace DataEditor.Core.Data
{
    /// <summary>一条校验问题；GUI 用它定位表/行/字段。</summary>
    public enum IssueSeverity
    {
        Error,
        Warning,
        Info,
    }

    public sealed class ValidationIssue
    {
        public ValidationIssue(IssueSeverity severity, string tableKey, string? rowKey,
            string? field, string message, string? filePath = null)
        {
            Severity = severity;
            TableKey = tableKey;
            RowKey = rowKey;
            Field = field;
            Message = message;
            FilePath = filePath;
        }

        public IssueSeverity Severity { get; }
        public string TableKey { get; }
        public string? RowKey { get; }
        public string? Field { get; }
        public string Message { get; }
        public string? FilePath { get; }

        public bool IsError => Severity == IssueSeverity.Error;

        public string Display =>
            $"[{Severity}] {TableKey}" +
            (string.IsNullOrEmpty(RowKey) ? "" : $"/{RowKey}") +
            (string.IsNullOrEmpty(Field) ? "" : $".{Field}") +
            ": " + Message;

        public JsonObject ToJson()
        {
            return new JsonObject
            {
                ["severity"] = Severity.ToString(),
                ["table"] = TableKey,
                ["row_key"] = RowKey,
                ["field"] = Field,
                ["message"] = Message,
                ["file"] = FilePath,
            };
        }
    }

    public sealed class ValidationReport
    {
        public List<ValidationIssue> Issues { get; } = new List<ValidationIssue>();

        public bool HasErrors
        {
            get
            {
                foreach (ValidationIssue issue in Issues)
                {
                    if (issue.IsError)
                        return true;
                }
                return false;
            }
        }

        public void Add(ValidationIssue issue) => Issues.Add(issue);

        public void Error(string table, string? row, string? field, string message, string? file = null)
            => Add(new ValidationIssue(IssueSeverity.Error, table, row, field, message, file));

        public void Warning(string table, string? row, string? field, string message, string? file = null)
            => Add(new ValidationIssue(IssueSeverity.Warning, table, row, field, message, file));

        public JsonArray ToJson()
        {
            var array = new JsonArray();
            foreach (ValidationIssue issue in Issues)
                array.Add(issue.ToJson());
            return array;
        }
    }
}
