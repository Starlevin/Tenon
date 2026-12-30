using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace LinkDesk.Core;

/// <summary>
/// 本机 ok-use MCP 引擎 HTTP 客户端。
/// 令牌仅从本机配置文件读取并放入请求头，绝不写入日志或界面明文展示。
/// </summary>
public sealed class LocalEngineClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(90) };
    private static readonly HttpClient PingHttp = new() { Timeout = TimeSpan.FromSeconds(12) };
    private int _nextId;

    public static string ReadEndpoint()
    {
        try
        {
            string serverJson = Path.Combine(AppPaths.OkUseDir, "server.json");
            if (File.Exists(serverJson))
            {
                var obj = JsonNode.Parse(File.ReadAllText(serverJson).TrimStart('\uFEFF')) as JsonObject;
                string? url = Str(obj?["url"]);
                if (!string.IsNullOrWhiteSpace(url))
                    return url.Trim();
            }
        }
        catch { }
        return "http://127.0.0.1:8791/mcp";
    }

    public static bool IsConfigured() =>
        File.Exists(Path.Combine(AppPaths.OkUseDir, "server.json")) ||
        File.Exists(Path.Combine(AppPaths.OkUseDir, "settings.json"));

    private static string? ReadToken()
    {
        try
        {
            // 优先 server.json（运行时最新令牌），其次 settings.json
            foreach (string file in new[] { "server.json", "settings.json" })
            {
                string path = Path.Combine(AppPaths.OkUseDir, file);
                if (!File.Exists(path)) continue;
                var obj = JsonNode.Parse(File.ReadAllText(path).TrimStart('\uFEFF')) as JsonObject;
                string? token = Str(obj?["token"]);
                if (!string.IsNullOrWhiteSpace(token)) return token;
            }
        }
        catch { }
        return null;
    }

    public async Task<JsonNode?> RpcAsync(string method, JsonObject? parameters = null, CancellationToken ct = default)
    {
        string endpoint = ReadEndpoint();
        string? token = ReadToken();

        var payload = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = Interlocked.Increment(ref _nextId),
            ["method"] = method
        };
        if (parameters != null)
            payload["params"] = parameters;

        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
        };
        req.Headers.Accept.Clear();
        req.Headers.Accept.ParseAdd("application/json");
        req.Headers.Accept.ParseAdd("text/event-stream");
        if (!string.IsNullOrEmpty(token))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        HttpResponseMessage resp;
        try
        {
            resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        }
        catch (TaskCanceledException)
        {
            throw new InvalidOperationException("连接本机引擎超时");
        }
        catch (Exception ex) when (ex is HttpRequestException || ex is System.ComponentModel.Win32Exception)
        {
            throw new InvalidOperationException("本机操作引擎未运行");
        }

        using (resp)
        {
            string body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"本机引擎返回异常（HTTP {(int)resp.StatusCode}）");

            JsonObject? msg = ParseResponse(body);
            if (msg == null)
                throw new InvalidOperationException("引擎返回为空或格式无法解析");

            if (msg["error"] is JsonNode err)
                throw new InvalidOperationException(Str(err["message"]) ?? err.ToJsonString());

            return msg["result"];
        }
    }

    private static JsonObject? ParseResponse(string body)
    {
        string trimmed = body.Trim().TrimStart('\uFEFF');
        if (trimmed.Length == 0) return null;
        if (trimmed.StartsWith('{'))
        {
            try { return JsonNode.Parse(trimmed) as JsonObject; } catch { return null; }
        }

        JsonObject? last = null;
        foreach (string rawLine in trimmed.Split('\n'))
        {
            string line = rawLine.Trim();
            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
            string data = line[5..].Trim();
            if (data.Length == 0 || data == "[DONE]") continue;
            try
            {
                if (JsonNode.Parse(data) is JsonObject o && (o.ContainsKey("result") || o.ContainsKey("error")))
                    last = o;
            }
            catch { }
        }
        return last;
    }

    public async Task<JsonNode> CallToolAsync(string name, JsonObject? args = null, CancellationToken ct = default)
    {
        var prms = new JsonObject
        {
            ["name"] = name,
            ["arguments"] = args ?? new JsonObject()
        };
        JsonNode? result = await RpcAsync("tools/call", prms, ct).ConfigureAwait(false);
        if (result == null)
            throw new InvalidOperationException($"操作 {name} 未返回结果");

        if (result["isError"] is JsonValue v && v.TryGetValue<bool>(out bool isErr) && isErr)
            throw new InvalidOperationException(TextFromContent(result));

        return result;
    }

    /// <summary>轻量 JSON-RPC ping 探测（独立短超时，避免重型 get_status 在高负载下误报离线）。</summary>
    public async Task PingAsync(CancellationToken ct = default)
    {
        string endpoint = ReadEndpoint();
        string? token = ReadToken();
        var payload = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = Interlocked.Increment(ref _nextId),
            ["method"] = "ping"
        };
        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
        };
        req.Headers.Accept.Clear();
        req.Headers.Accept.ParseAdd("application/json");
        req.Headers.Accept.ParseAdd("text/event-stream");
        if (!string.IsNullOrEmpty(token))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using HttpResponseMessage resp = await PingHttp.SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"HTTP {(int)resp.StatusCode}");
    }

    public async Task<JsonObject> GetStatusAsync(CancellationToken ct = default)
    {
        JsonNode result = await CallToolAsync("get_status", new JsonObject(), ct).ConfigureAwait(false);
        string text = TextFromContent(result).Trim();
        if (JsonNode.Parse(text) is JsonObject obj)
            return obj;
        throw new InvalidOperationException("状态格式无效");
    }

    public async Task<int> CountToolsAsync(CancellationToken ct = default)
    {
        JsonNode? result = await RpcAsync("tools/list", new JsonObject(), ct).ConfigureAwait(false);
        return result?["tools"] is JsonArray arr ? arr.Count : 0;
    }

    public async Task<byte[]?> ScreenshotBytesAsync(int maxSize = 1440, CancellationToken ct = default)
    {
        JsonNode result = await CallToolAsync("screenshot", new JsonObject { ["max_size"] = maxSize }, ct).ConfigureAwait(false);
        if (result["content"] is not JsonArray arr) return null;
        foreach (JsonNode? block in arr)
        {
            if (block is not JsonObject obj) continue;
            if (Str(obj["type"]) != "image") continue;
            string? b64 = Str(obj["data"]);
            if (!string.IsNullOrEmpty(b64))
                return Convert.FromBase64String(b64);
        }
        return null;
    }

    public static string TextFromContent(JsonNode? result)
    {
        if (result?["content"] is not JsonArray arr)
            return result?.ToJsonString() ?? "";
        var sb = new StringBuilder();
        foreach (JsonNode? block in arr)
        {
            if (block is JsonObject obj && Str(obj["type"]) == "text" && Str(obj["text"]) is string text)
                sb.Append(text);
        }
        return sb.ToString();
    }

    public static JsonArray? ParseArray(string text, params string[] keys)
    {
        try
        {
            JsonNode? node = JsonNode.Parse(text);
            if (node is JsonArray a) return a;
            if (node is JsonObject o)
            {
                foreach (string k in keys)
                    if (o[k] is JsonArray ka) return ka;
                foreach (var kv in o)
                    if (kv.Value is JsonArray va) return va;
            }
        }
        catch { }
        return null;
    }

    public static string? Str(JsonNode? n) =>
        n is JsonValue v && v.TryGetValue<string>(out string? s) ? s : null;

    public static string? NodeToText(JsonNode? n)
    {
        if (n is not JsonValue v) return null;
        if (v.TryGetValue<bool>(out bool b)) return b ? "开启" : "关闭";
        if (v.TryGetValue<string>(out string? s)) return s;
        if (v.TryGetValue<long>(out long l)) return l.ToString();
        if (v.TryGetValue<int>(out int i)) return i.ToString();
        if (v.TryGetValue<double>(out double d)) return d.ToString("0.##");
        return v.ToJsonString();
    }

    public static long ReadLong(JsonObject? obj, params string[] keys)
    {
        if (obj == null) return 0;
        foreach (string k in keys)
        {
            if (obj[k] is not JsonValue v) continue;
            if (v.TryGetValue<long>(out long l)) return l;
            if (v.TryGetValue<int>(out int i)) return i;
            if (v.TryGetValue<double>(out double d)) return (long)d;
            if (v.TryGetValue<string>(out string? s) && long.TryParse(s.Trim(), out long p)) return p;
        }
        return 0;
    }

    /// <summary>安全读取本机 ok-use settings.json 中的非敏感开关信息。</summary>
    public static (string AdminMode, bool AutoApprove, string UpdateMode) ReadSafeEngineFlags()
    {
        try
        {
            string p = Path.Combine(AppPaths.OkUseDir, "settings.json");
            if (!File.Exists(p)) return ("未检测到", false, "—");
            var obj = JsonNode.Parse(File.ReadAllText(p).TrimStart('\uFEFF')) as JsonObject;
            string admin = Str(obj?["admin_mode"]) ?? "standard";
            bool autoApprove = obj?["auto_approve"] is JsonValue v && v.TryGetValue<bool>(out bool b) && b;
            string upd = Str(obj?["auto_update"]) ?? "—";
            return (admin, autoApprove, upd);
        }
        catch
        {
            return ("未知", false, "—");
        }
    }
}
