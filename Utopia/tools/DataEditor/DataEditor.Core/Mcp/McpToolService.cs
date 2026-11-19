using System;
using System.ComponentModel;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using DataEditor.Core.Ipc;
using ModelContextProtocol.Server;

namespace DataEditor.Core.Mcp
{
    /// <summary>MCP tools/list 暴露的 11 个工具；返回 JSON 文本。</summary>
    [McpServerToolType]
    public sealed class McpToolService
    {
        private readonly IMcpBackend _backend;

        public McpToolService(IMcpBackend backend)
        {
            _backend = backend;
        }

        [McpServerTool(Name = "list_tables"), Description("列出 data/ 下的全部内容表、行数与句柄类型。")]
        public Task<string> ListTables(CancellationToken ct = default)
        {
            return Invoke("list_tables", null, ct);
        }

        [McpServerTool(Name = "get_schema"), Description("读取一张表的字段 Schema（类型、枚举、引用、分组、默认值）。")]
        public Task<string> GetSchema(
            [Description("表 key，如 items / skills / towns")] string table,
            CancellationToken ct = default)
        {
            return Invoke("get_schema", Params(("table", table)), ct);
        }

        [McpServerTool(Name = "query_rows"), Description("搜索/筛选/分页读取一张表的行。")]
        public Task<string> QueryRows(
            [Description("表 key")] string table,
            [Description("全文搜索文本，可空")] string search = "",
            [Description("精确筛选字段名，可空")] string filter_field = "",
            [Description("筛选值，可空")] string filter_value = "",
            [Description("偏移，默认 0")] int offset = 0,
            [Description("条数，默认 100，最大 500")] int limit = 100,
            CancellationToken ct = default)
        {
            return Invoke("query_rows", Params(
                ("table", table), ("search", search), ("filter_field", filter_field),
                ("filter_value", filter_value), ("offset", offset), ("limit", limit)), ct);
        }

        [McpServerTool(Name = "get_row"), Description("按 row_key 读取一行完整 JSON。")]
        public Task<string> GetRow(
            [Description("表 key")] string table,
            [Description("行键；文件行为 id，嵌套行为 term:0 / role:1 / key:market 等")] string row_key,
            CancellationToken ct = default)
        {
            return Invoke("get_row", Params(("table", table), ("row_key", row_key)), ct);
        }

        [McpServerTool(Name = "create_row"), Description("新建一行；自动生成 ID、文件名与表末尾句柄，并立即校验+备份+原子写。")]
        public Task<string> CreateRow(
            [Description("表 key")] string table,
            [Description("ID 后缀，只允许 a-z 0-9 _")] string id_suffix = "",
            [Description("聚合表的嵌套集合 key，可空")] string collection = "",
            [Description("可选的行 JSON 模板")] string row_json = "{}",
            CancellationToken ct = default)
        {
            return Invoke("create_row", Params(
                ("table", table), ("id_suffix", id_suffix), ("collection", collection),
                ("row_json", row_json)), ct);
        }

        [McpServerTool(Name = "update_row"), Description("更新一行（JSON merge patch）；立即校验+备份+原子写。")]
        public Task<string> UpdateRow(
            [Description("表 key")] string table,
            [Description("行键")] string row_key,
            [Description("要合并的字段 JSON")] string patch_json,
            [Description("可选：读取时的 version，用于乐观并发")] string expected_version = "",
            CancellationToken ct = default)
        {
            return Invoke("update_row", Params(
                ("table", table), ("row_key", row_key), ("patch_json", patch_json),
                ("expected_version", expected_version)), ct);
        }

        [McpServerTool(Name = "delete_row"), Description("删除一行；危险操作，必须 confirm=true。")]
        public Task<string> DeleteRow(
            [Description("表 key")] string table,
            [Description("行键")] string row_key,
            [Description("必须为 true")] bool confirm = false,
            CancellationToken ct = default)
        {
            return Invoke("delete_row", Params(("table", table), ("row_key", row_key), ("confirm", confirm)), ct);
        }

        [McpServerTool(Name = "validate"), Description("运行 Schema + SimCore content-validate；可指定表/行。")]
        public Task<string> Validate(
            [Description("表 key，可空")] string table = "",
            [Description("行键，可空")] string row_key = "",
            CancellationToken ct = default)
        {
            return Invoke("validate", Params(("table", table), ("row_key", row_key)), ct);
        }

        [McpServerTool(Name = "assign_handle"), Description("返回下一个末尾句柄；给 row_key 时写回该行。")]
        public Task<string> AssignHandle(
            [Description("表 key")] string table,
            [Description("行键，可空")] string row_key = "",
            CancellationToken ct = default)
        {
            return Invoke("assign_handle", Params(("table", table), ("row_key", row_key)), ct);
        }

        [McpServerTool(Name = "import_table"), Description("整表导入；replace 必须 confirm=true。")]
        public Task<string> ImportTable(
            [Description("表 key")] string table,
            [Description("JSON 数组或对象")] string content_json,
            [Description("merge 或 replace")] string mode = "merge",
            [Description("replace 时必须为 true")] bool confirm = false,
            CancellationToken ct = default)
        {
            return Invoke("import_table", Params(
                ("table", table), ("content_json", content_json), ("mode", mode),
                ("confirm", confirm)), ct);
        }

        [McpServerTool(Name = "export_table"), Description("导出整表 JSON（行表为数组，聚合表为原结构）。")]
        public Task<string> ExportTable(
            [Description("表 key")] string table,
            CancellationToken ct = default)
        {
            return Invoke("export_table", Params(("table", table)), ct);
        }

        private async Task<string> Invoke(string method, JsonObject? parameters, CancellationToken ct)
        {
            try
            {
                JsonNode? result = await _backend.InvokeAsync(method, parameters, ct).ConfigureAwait(false);
                return result?.ToJsonString() ?? "{}";
            }
            catch (IpcException ex)
            {
                return new JsonObject
                {
                    ["ok"] = false,
                    ["error"] = ex.Message,
                    ["code"] = ex.Code,
                    ["method"] = method,
                }.ToJsonString();
            }
            catch (Exception ex)
            {
                return new JsonObject
                {
                    ["ok"] = false,
                    ["error"] = ex.Message,
                    ["method"] = method,
                }.ToJsonString();
            }
        }

        private static JsonObject Params(params (string Key, object? Value)[] values)
        {
            var obj = new JsonObject();
            foreach ((string key, object? value) in values)
            {
                obj[key] = value switch
                {
                    null => null,
                    string text => JsonValue.Create(text),
                    int number => JsonValue.Create(number),
                    long number => JsonValue.Create(number),
                    bool flag => JsonValue.Create(flag),
                    JsonNode node => node.DeepClone(),
                    _ => JsonValue.Create(value.ToString()),
                };
            }
            return obj;
        }
    }
}
