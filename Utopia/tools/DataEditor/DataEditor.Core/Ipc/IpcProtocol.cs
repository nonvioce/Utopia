using System;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DataEditor.Core.Ipc
{
    public sealed class IpcRequest
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Method { get; set; } = string.Empty;
        public JsonObject? Params { get; set; }
        public string Token { get; set; } = string.Empty;

        public string? ParamString(string key)
        {
            if (Params == null || !Params.TryGetPropertyValue(key, out JsonNode? node) || node == null)
                return null;
            if (node is JsonValue value && value.TryGetValue(out string? text))
                return text;
            return node.ToJsonString();
        }

        public int ParamInt(string key, int fallback)
        {
            if (Params == null || !Params.TryGetPropertyValue(key, out JsonNode? node) || node == null)
                return fallback;
            if (node is JsonValue value && value.TryGetValue(out int number))
                return number;
            if (node is JsonValue textValue && textValue.TryGetValue(out string? text) &&
                int.TryParse(text, out int parsed))
                return parsed;
            return fallback;
        }

        public bool ParamBool(string key, bool fallback)
        {
            if (Params == null || !Params.TryGetPropertyValue(key, out JsonNode? node) || node == null)
                return fallback;
            if (node is JsonValue value && value.TryGetValue(out bool flag))
                return flag;
            return fallback;
        }
    }

    public sealed class IpcResponse
    {
        public string Id { get; set; } = string.Empty;
        public bool Ok { get; set; }
        public JsonNode? Result { get; set; }
        public string? Error { get; set; }
        public string? ErrorCode { get; set; }

        public static IpcResponse Success(string id, JsonNode? result)
        {
            return new IpcResponse { Id = id, Ok = true, Result = result };
        }

        public static IpcResponse Fail(string id, string error, string code)
        {
            return new IpcResponse { Id = id, Ok = false, Error = error, ErrorCode = code };
        }
    }

    public sealed class IpcException : Exception
    {
        public IpcException(string message, string code) : base(message)
        {
            Code = code;
        }

        public string Code { get; }
    }

    /// <summary>JSON Lines 协议：一行一个请求/响应。</summary>
    public static class IpcProtocol
    {
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
        };

        public static string Serialize(IpcRequest request) => JsonSerializer.Serialize(request, Options);
        public static string Serialize(IpcResponse response) => JsonSerializer.Serialize(response, Options);

        public static IpcRequest? ParseRequest(string line)
        {
            try { return JsonSerializer.Deserialize<IpcRequest>(line, Options); }
            catch (JsonException) { return null; }
        }

        public static IpcResponse? ParseResponse(string line)
        {
            try { return JsonSerializer.Deserialize<IpcResponse>(line, Options); }
            catch (JsonException) { return null; }
        }
    }
}
