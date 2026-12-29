using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;

namespace LinkDesk.Core;

/// <summary>本机网关媒体直链分享客户端（仅直连 127.0.0.1:18791/local/*）。</summary>
public static class MediaShareClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    public sealed record ShareResult(string Url, string Name, string Mime, double SizeMb, int TtlMinutes);

    public sealed record GatewayStatus(bool Online, bool HasLocalShareApi, bool HasFfmpeg, int ActiveShares);

    public static async Task<GatewayStatus> GetStatusAsync()
    {
        try
        {
            using var resp = await Http.GetAsync("http://127.0.0.1:18791/local/status").ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return new GatewayStatus(false, false, false, 0);
            var obj = JsonNode.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false)) as JsonObject;
            bool ffmpeg = obj?["ffmpeg"] is JsonValue fv && fv.TryGetValue<bool>(out bool f) && f;
            int active = obj?["active_shares"] is JsonValue av && av.TryGetValue<int>(out int a) ? a : 0;
            return new GatewayStatus(true, true, ffmpeg, active);
        }
        catch
        {
            return new GatewayStatus(false, false, false, 0);
        }
    }

    public static async Task<ShareResult> ShareFileAsync(string filePath, int ttlMinutes = 15)
    {
        var payload = new JsonObject
        {
            ["path"] = filePath,
            ["ttl_minutes"] = Math.Clamp(ttlMinutes, 1, 120)
        };
        using var req = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:18791/local/share")
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
        };
        using var resp = await Http.SendAsync(req).ConfigureAwait(false);
        string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
        var obj = JsonNode.Parse(body) as JsonObject;
        if (!resp.IsSuccessStatusCode)
        {
            string err = LocalEngineClient.Str(obj?["error"]) ?? $"HTTP {(int)resp.StatusCode}";
            throw new InvalidOperationException(err);
        }
        return new ShareResult(
            LocalEngineClient.Str(obj?["url"]) ?? "",
            LocalEngineClient.Str(obj?["name"]) ?? Path.GetFileName(filePath),
            LocalEngineClient.Str(obj?["mime"]) ?? "",
            obj?["size_mb"] is JsonValue sv && sv.TryGetValue<double>(out double mb) ? mb : 0,
            obj?["ttl_minutes"] is JsonValue tv && tv.TryGetValue<int>(out int t) ? t : ttlMinutes
        );
    }
}
