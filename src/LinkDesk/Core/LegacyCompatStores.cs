using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace LinkDesk.Core;

public sealed class PairState
{
    public bool Exists { get; set; }
    public string Path { get; set; } = "";
    public string? Hash { get; set; }
    public bool Permanent { get; set; }
    public bool DesktopEnabled { get; set; }
}

/// <summary>配对状态存储（兼容旧版 pair.json，新安装默认落在 %APPDATA%\LinkDesk\pair.json）。</summary>
public static class PairStore
{
    public static string ActivePath => AppPaths.ResolvePairFile();

    public static PairState Read()
    {
        string path = ActivePath;
        var st = new PairState { Path = path };
        try
        {
            if (!File.Exists(path)) return st;
            st.Exists = true;
            var obj = JsonNode.Parse(File.ReadAllText(path).TrimStart('\uFEFF')) as JsonObject;
            if (obj == null) return st;
            st.Hash = LocalEngineClient.Str(obj["hash"]);
            st.Permanent = obj["permanent"] is JsonValue pv && pv.TryGetValue<bool>(out bool p) && p;
            st.DesktopEnabled = obj["desktop_enabled"] is JsonValue dv && dv.TryGetValue<bool>(out bool d) && d;
        }
        catch (Exception ex)
        {
            AppLog.Write("读取 pair.json 失败: " + ex.Message);
        }
        return st;
    }

    public static void SetDesktopEnabled(bool enabled)
    {
        string path = ActivePath;
        JsonObject obj = File.Exists(path)
            ? (JsonNode.Parse(File.ReadAllText(path).TrimStart('\uFEFF')) as JsonObject ?? new JsonObject())
            : new JsonObject();
        obj["desktop_enabled"] = enabled;
        WriteAtomic(path, obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    public static string RotatePrimaryToken()
    {
        string raw = TokenStore.GenerateRawToken();
        string path = ActivePath;
        JsonObject obj = File.Exists(path)
            ? (JsonNode.Parse(File.ReadAllText(path).TrimStart('\uFEFF')) as JsonObject ?? new JsonObject())
            : new JsonObject { ["desktop_enabled"] = true };
        obj["hash"] = TokenStore.Sha256Hex(raw);
        obj["permanent"] = true;
        obj.Remove("expires");
        WriteAtomic(path, obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return raw;
    }

    public static string MaskFingerprint(string? hash)
    {
        if (string.IsNullOrWhiteSpace(hash)) return "未设置";
        string h = hash.Trim();
        if (h.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) h = h[7..];
        return h.Length > 8 ? $"{h[..4]}…{h[^4..]}" : h;
    }

    internal static void WriteAtomic(string path, string content)
    {
        string? dir = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = path + ".new";
        File.WriteAllText(tmp, content, new UTF8Encoding(false));
        File.Move(tmp, path, true);
    }
}

/// <summary>访问策略（默认平衡安全，同时兼容旧版 access-policy.json 热生效）。</summary>
public sealed class AccessPolicy
{
    [JsonPropertyName("writable_roots")] public List<string> WritableRoots { get; set; } = new();
    [JsonPropertyName("blocked_paths")] public List<string> BlockedPaths { get; set; } = new();
    [JsonPropertyName("allow_workspace")] public bool AllowWorkspace { get; set; } = true;
    [JsonPropertyName("allow_command")] public bool AllowCommand { get; set; } = true;
    [JsonPropertyName("allow_private_desktop")] public bool AllowPrivateDesktop { get; set; } = true;
    [JsonPropertyName("approval_enabled")] public bool ApprovalEnabled { get; set; }
    [JsonPropertyName("approval_pin_hash")] public string ApprovalPinHash { get; set; } = "";
    [JsonPropertyName("approval_timeout_sec")] public int ApprovalTimeoutSec { get; set; } = 120;
    [JsonPropertyName("approval_auto_until")] public double ApprovalAutoUntil { get; set; }
    [JsonPropertyName("approval_high_risk_tools")] public List<string> ApprovalHighRiskTools { get; set; } =
        new() { "run_command", "kill_process", "start_job", "launch" };
}

public static class AccessPolicyStore
{
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static string ActivePath => Path.Combine(AppPaths.ResolveBridgeDataDir(), "access-policy.json");

    public static List<string> DefaultWritableRoots() =>
        new() { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Desktop") };

    public static AccessPolicy Load()
    {
        try
        {
            if (File.Exists(ActivePath))
            {
                var p = JsonSerializer.Deserialize<AccessPolicy>(File.ReadAllText(ActivePath).TrimStart('\uFEFF'), Opt);
                if (p != null)
                {
                    if (p.WritableRoots.Count == 0) p.WritableRoots = DefaultWritableRoots();
                    return p;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("读取 access-policy.json 失败: " + ex.Message);
        }
        return new AccessPolicy { WritableRoots = DefaultWritableRoots() };
    }

    /// <summary>根据实际生效的 access-policy.json 推导真实权限预设，避免界面显示与实际策略失步。</summary>
    public static string DerivePreset(AccessPolicy p)
    {
        if (!p.AllowCommand && !p.AllowPrivateDesktop) return "readonly";
        if (p.AllowCommand && !p.ApprovalEnabled) return "full";
        return "balanced";
    }

    public static void Save(AccessPolicy policy)
    {
        PairStore.WriteAtomic(ActivePath, JsonSerializer.Serialize(policy, Opt));
        string derived = DerivePreset(policy);
        if (AppConfigStore.Current.SecurityPreset != derived)
        {
            AppConfigStore.Current.SecurityPreset = derived;
            AppConfigStore.Save();
        }
    }

    /// <summary>按三档预设一键调整安全策略（readonly / balanced / full）。</summary>
    public static void ApplyPreset(string preset)
    {
        var p = Load();
        switch (preset)
        {
            case "readonly":
                p.AllowWorkspace = true;
                p.AllowCommand = false;
                p.AllowPrivateDesktop = false;
                p.ApprovalEnabled = true;
                break;
            case "full":
                p.AllowWorkspace = true;
                p.AllowCommand = true;
                p.AllowPrivateDesktop = true;
                p.ApprovalEnabled = false;
                break;
            default:
                p.AllowWorkspace = true;
                p.AllowCommand = true;
                p.AllowPrivateDesktop = true;
                p.ApprovalEnabled = true;
                break;
        }
        Save(p);
    }
}

/// <summary>独立访问令牌（仅存 SHA-256 哈希，不存明文）。</summary>
public sealed class AccessTokenRecord
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("scope")] public string Scope { get; set; } = "readonly"; // readonly / workspace / full
    [JsonPropertyName("hash")] public string Hash { get; set; } = "";
    [JsonPropertyName("permanent")] public bool Permanent { get; set; } = true;
    [JsonPropertyName("expires")] public long Expires { get; set; }
    [JsonPropertyName("revoked")] public bool Revoked { get; set; }
    [JsonPropertyName("created_at")] public string CreatedAt { get; set; } = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
}

public static class TokenStore
{
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static string ActivePath => Path.Combine(AppPaths.ResolveBridgeDataDir(), "tokens.json");

    public static List<AccessTokenRecord> Load()
    {
        try
        {
            if (File.Exists(ActivePath))
                return JsonSerializer.Deserialize<List<AccessTokenRecord>>(File.ReadAllText(ActivePath).TrimStart('\uFEFF'), Opt) ?? new();
        }
        catch { }
        return new();
    }

    public static void Save(List<AccessTokenRecord> items) =>
        PairStore.WriteAtomic(ActivePath, JsonSerializer.Serialize(items, Opt));

    public static string GenerateRawToken()
    {
        byte[] buf = new byte[24];
        RandomNumberGenerator.Fill(buf);
        return Convert.ToBase64String(buf).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    public static string Sha256Hex(string raw) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
}

/// <summary>待审批操作记录。</summary>
public sealed class ApprovalRecord
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("tool")] public string Tool { get; set; } = "";
    [JsonPropertyName("summary")] public string Summary { get; set; } = "";
    [JsonPropertyName("token_label")] public string TokenLabel { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "pending";
    [JsonPropertyName("created_at")] public string CreatedAt { get; set; } = "";
    [JsonPropertyName("decided_at")] public string DecidedAt { get; set; } = "";
}

public static class ApprovalStore
{
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static string ActivePath => Path.Combine(AppPaths.ResolveBridgeDataDir(), "approvals.json");

    public static List<ApprovalRecord> Load()
    {
        try
        {
            if (File.Exists(ActivePath))
                return JsonSerializer.Deserialize<List<ApprovalRecord>>(File.ReadAllText(ActivePath).TrimStart('\uFEFF'), Opt) ?? new();
        }
        catch { }
        return new();
    }

    public static void Decide(string id, string status)
    {
        var items = Load();
        var target = items.FirstOrDefault(x => x.Id == id);
        if (target == null) return;
        target.Status = status;
        target.DecidedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ssK");
        PairStore.WriteAtomic(ActivePath, JsonSerializer.Serialize(items, Opt));
    }

    public static void PauseApprovalForMinutes(int minutes)
    {
        var p = AccessPolicyStore.Load();
        p.ApprovalAutoUntil = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + minutes * 60;
        AccessPolicyStore.Save(p);
    }
}

/// <summary>多设备列表（独立保存在 %APPDATA%\LinkDesk\devices.json）。</summary>
public sealed class DeviceRecord
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("note")] public string Note { get; set; } = "";
}

public static class DeviceStore
{
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static List<DeviceRecord> Load()
    {
        try
        {
            if (File.Exists(AppPaths.DevicesFile))
            {
                var list = JsonSerializer.Deserialize<List<DeviceRecord>>(File.ReadAllText(AppPaths.DevicesFile).TrimStart('\uFEFF'), Opt);
                if (list != null && list.Count > 0) return list;
            }
        }
        catch { }
        return new()
        {
            new() { Id = "local", Name = Environment.MachineName, Url = "http://127.0.0.1:18797", Note = "当前电脑" }
        };
    }

    public static void Save(List<DeviceRecord> list) =>
        PairStore.WriteAtomic(AppPaths.DevicesFile, JsonSerializer.Serialize(list, Opt));

    public static async Task<bool> ProbeAsync(string baseUrl)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2.5) };
            using var resp = await http.GetAsync(baseUrl.TrimEnd('/') + "/health").ConfigureAwait(false);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }
}
