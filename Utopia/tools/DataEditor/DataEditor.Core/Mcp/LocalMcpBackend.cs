using System;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using DataEditor.Core.Data;

namespace DataEditor.Core.Mcp
{
    /// <summary>GUI 未启动时的只读后端：读 JSON/Schema，写操作明确拒绝。</summary>
    public sealed class LocalMcpBackend : IMcpBackend
    {
        private readonly ContentStore _store;
        private readonly ContentOperations _operations;
        private readonly string _writeCode;

        public LocalMcpBackend(ContentStoreOptions options, string writeCode = "GUI_NOT_RUNNING")
        {
            _store = ContentStore.Load(options);
            _operations = new ContentOperations(_store);
            _writeCode = writeCode;
        }

        public bool CanWrite => false;

        public Task<JsonNode?> InvokeAsync(string method, JsonObject? parameters, CancellationToken ct)
        {
            JsonNode? result = method switch
            {
                "list_tables" => _operations.ListTables(),
                "get_schema" => _operations.GetSchema(Str(parameters, "table")),
                "query_rows" => _operations.QueryRows(Str(parameters, "table"),
                    StrOrNull(parameters, "search"), StrOrNull(parameters, "filter_field"),
                    StrOrNull(parameters, "filter_value"), Int(parameters, "offset", 0),
                    Int(parameters, "limit", 100)),
                "get_row" => _operations.GetRow(Str(parameters, "table"), Str(parameters, "row_key")),
                "validate" => _operations.Validate(StrOrNull(parameters, "table"), StrOrNull(parameters, "row_key")),
                "export_table" => _operations.ExportTable(Str(parameters, "table")),
                "assign_handle" => string.IsNullOrWhiteSpace(StrOrNull(parameters, "row_key"))
                    ? _operations.AssignHandle(Str(parameters, "table"), null)
                    : WriteRejected(method),
                _ => WriteRejected(method),
            };
            return Task.FromResult(result);
        }

        private JsonNode WriteRejected(string method)
        {
            return new JsonObject
            {
                ["ok"] = false,
                ["error"] = _writeCode == "DATA_ROOT_MISMATCH"
                    ? "当前 GUI 的 data 根与 --data 不一致；请打开对应数据目录的编辑器。"
                    : "请先打开数据编辑器；GUI 未启动时 MCP 只读。",
                ["code"] = _writeCode,
                ["method"] = method,
            };
        }

        private static string Str(JsonObject? p, string key)
        {
            return StrOrNull(p, key) ?? string.Empty;
        }

        private static string? StrOrNull(JsonObject? p, string key)
        {
            if (p == null || !p.TryGetPropertyValue(key, out JsonNode? node) || node == null)
                return null;
            if (node is JsonValue value && value.TryGetValue(out string? text))
                return text;
            return node.ToJsonString();
        }

        private static int Int(JsonObject? p, string key, int fallback)
        {
            if (p == null || !p.TryGetPropertyValue(key, out JsonNode? node) || node == null)
                return fallback;
            if (node is JsonValue value && value.TryGetValue(out int number))
                return number;
            return fallback;
        }
    }
}
