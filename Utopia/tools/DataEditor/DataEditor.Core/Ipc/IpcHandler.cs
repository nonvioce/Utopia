using System;
using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using DataEditor.Core.Data;

namespace DataEditor.Core.Ipc
{
    /// <summary>把 MCP 工具名映射到 ContentOperations；写操作单表事务 + 只保存本次触达文件。</summary>
    public sealed class IpcHandler
    {
        private readonly ContentOperations _operations;
        private readonly ContentStore _store;

        public IpcHandler(ContentStore store)
        {
            _store = store;
            _operations = new ContentOperations(store);
        }

        public Task<IpcResponse> HandleAsync(IpcRequest request)
        {
            try
            {
                IpcResponse response = request.Method switch
                {
                    "ping" => IpcResponse.Success(request.Id, Ping()),
                    "list_tables" => IpcResponse.Success(request.Id, _operations.ListTables()),
                    "get_schema" => IpcResponse.Success(request.Id, _operations.GetSchema(Required(request, "table"))),
                    "query_rows" => IpcResponse.Success(request.Id, QueryRows(request)),
                    "get_row" => IpcResponse.Success(request.Id,
                        _operations.GetRow(Required(request, "table"), Required(request, "row_key"))),
                    "create_row" => Write(request, Required(request, "table"), () => _operations.CreateRow(
                        Required(request, "table"), request.ParamString("id_suffix") ?? "",
                        request.ParamString("collection"), request.ParamString("row_json"))),
                    "update_row" => Write(request, Required(request, "table"), () => _operations.UpdateRow(
                        Required(request, "table"), Required(request, "row_key"),
                        request.ParamString("patch_json") ?? "{}", request.ParamString("expected_version"))),
                    "delete_row" => Write(request, Required(request, "table"), () => _operations.DeleteRow(
                        Required(request, "table"), Required(request, "row_key"),
                        request.ParamBool("confirm", false))),
                    "validate" => IpcResponse.Success(request.Id,
                        _operations.Validate(request.ParamString("table"), request.ParamString("row_key"))),
                    "assign_handle" => AssignHandle(request),
                    "import_table" => Write(request, Required(request, "table"), () => _operations.ImportTable(
                        Required(request, "table"), request.ParamString("content_json") ?? "",
                        request.ParamString("mode") ?? "merge", request.ParamBool("confirm", false))),
                    "export_table" => IpcResponse.Success(request.Id,
                        _operations.ExportTable(Required(request, "table"))),
                    "save" => IpcResponse.Success(request.Id, SaveJson()),
                    _ => IpcResponse.Fail(request.Id, "未知方法: " + request.Method, "UNKNOWN_METHOD"),
                };
                return Task.FromResult(response);
            }
            catch (Exception ex)
            {
                return Task.FromResult(IpcResponse.Fail(request.Id, ex.Message, "HANDLER_ERROR"));
            }
        }

        private IpcResponse AssignHandle(IpcRequest request)
        {
            string table = Required(request, "table");
            string? rowKey = request.ParamString("row_key");
            if (string.IsNullOrWhiteSpace(rowKey))
                return IpcResponse.Success(request.Id, _operations.AssignHandle(table, null));
            return Write(request, table, () => _operations.AssignHandle(table, rowKey));
        }

        private IpcResponse Write(IpcRequest request, string tableKey, Func<JsonObject> action)
        {
            TableSnapshot snapshot = _store.CaptureTable(tableKey);
            _store.BeginTrack();
            try
            {
                JsonObject result = action();
                bool ok = result["ok"] is JsonValue okValue && okValue.TryGetValue(out bool flag) && flag;
                if (!ok)
                {
                    Rollback(snapshot);
                    return IpcResponse.Success(request.Id, result);
                }
                TrackImportPaths(result);
                SaveResult saved;
                try
                {
                    saved = _store.SaveTracked();
                }
                catch (Exception ex)
                {
                    Rollback(snapshot);
                    result["ok"] = false;
                    result["error"] = ex.Message;
                    return IpcResponse.Success(request.Id, result);
                }
                if (!saved.Success)
                {
                    Rollback(snapshot);
                    result["ok"] = false;
                    result["error"] = saved.Error;
                    result["report"] = saved.Report?.ToJson();
                    return IpcResponse.Success(request.Id, result);
                }
                result["saved"] = true;
                result["backup"] = saved.BackupDir;
                RefreshRowDetail(result);
                return IpcResponse.Success(request.Id, result);
            }
            catch
            {
                Rollback(snapshot);
                throw;
            }
        }

        /// <summary>回滚内存表并清理 tracking;回滚自身失败不能遮蔽原始异常。</summary>
        private void Rollback(TableSnapshot snapshot)
        {
            try { _store.RestoreTable(snapshot); }
            catch (Exception ex) { Debug.WriteLine("Ipc rollback failed: " + ex.Message); }
            finally { _store.ClearTracking(); }
        }

        private void TrackImportPaths(JsonObject result)
        {
            if (result["paths"] is JsonArray paths)
            {
                foreach (JsonNode? path in paths)
                {
                    if (path is JsonValue value && value.TryGetValue(out string? text) && text != null)
                        _store.TrackPath(text);
                }
            }
            if (result["deleted_paths"] is JsonArray deletes)
            {
                foreach (JsonNode? path in deletes)
                {
                    if (path is JsonValue value && value.TryGetValue(out string? text) && text != null)
                        _store.TrackDelete(text);
                }
            }
        }

        private void RefreshRowDetail(JsonObject result)
        {
            string? table = result["table"]?.GetValue<string>();
            string? rowKey = result["row_key"]?.GetValue<string>();
            if (table == null || rowKey == null)
                return;
            JsonObject detail = _operations.GetRow(table, rowKey);
            if (detail["ok"]?.GetValue<bool>() == true)
            {
                result["row"] = detail["row"]?.DeepClone();
                result["version"] = detail["version"]?.DeepClone();
                result["file"] = detail["file"]?.DeepClone();
            }
        }

        private JsonObject QueryRows(IpcRequest request)
        {
            return _operations.QueryRows(
                Required(request, "table"),
                request.ParamString("search"),
                request.ParamString("filter_field"),
                request.ParamString("filter_value"),
                request.ParamInt("offset", 0),
                request.ParamInt("limit", 100));
        }

        private static string Required(IpcRequest request, string key)
        {
            string? value = request.ParamString(key);
            if (string.IsNullOrWhiteSpace(value))
                throw new ArgumentException("缺少参数: " + key);
            return value!;
        }

        private JsonObject Ping()
        {
            return new JsonObject
            {
                ["pong"] = true,
                ["pid"] = Environment.ProcessId,
                ["data_root"] = _store.DataRoot,
                ["read_only"] = _store.ReadOnly,
                ["dirty"] = _store.HasDirty,
            };
        }

        private JsonObject SaveJson()
        {
            SaveResult result = _store.Save();
            return new JsonObject
            {
                ["ok"] = result.Success,
                ["error"] = result.Error,
                ["backup"] = result.BackupDir,
                ["report"] = result.Report?.ToJson(),
            };
        }
    }
}
