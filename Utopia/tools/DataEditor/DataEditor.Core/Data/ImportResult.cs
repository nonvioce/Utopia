using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace DataEditor.Core.Data
{
    /// <summary>整表导入结果；Paths/DeletedPaths 供 MCP 只保存本次触达文件。</summary>
    public sealed class ImportResult
    {
        public bool Ok { get; init; }
        public string? Error { get; init; }
        public string? Code { get; init; }
        public string Table { get; init; } = string.Empty;
        public int Created { get; init; }
        public int Updated { get; init; }
        public int Deleted { get; init; }
        public List<string> Paths { get; init; } = new List<string>();
        public List<string> DeletedPaths { get; init; } = new List<string>();

        public static ImportResult Fail(string error, string code) =>
            new ImportResult { Ok = false, Error = error, Code = code };

        public JsonObject ToJson()
        {
            var obj = new JsonObject
            {
                ["ok"] = Ok,
                ["table"] = Table,
                ["created"] = Created,
                ["updated"] = Updated,
                ["deleted"] = Deleted,
                ["paths"] = ToArray(Paths),
                ["deleted_paths"] = ToArray(DeletedPaths),
            };
            if (!Ok)
            {
                obj["error"] = Error;
                obj["code"] = Code;
            }
            return obj;
        }

        private static JsonArray ToArray(IEnumerable<string> values)
        {
            var array = new JsonArray();
            foreach (string value in values)
                array.Add(value);
            return array;
        }
    }
}
