using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LinkDesk.Core;

/// <summary>LinkDesk 核心应用配置（持久化到 %APPDATA%\LinkDesk\config.json）。</summary>
public sealed class AppConfig
{
    /// <summary>是否已完成首次运行引导。</summary>
    [JsonPropertyName("onboarding_completed")] public bool OnboardingCompleted { get; set; }

    /// <summary>主题模式：light（默认温暖浅色）或 dark（静谧深色）。</summary>
    [JsonPropertyName("theme_mode")] public string ThemeMode { get; set; } = "light";

    /// <summary>材质模式：liquid（液态玻璃 Acrylic + 折射边）/ mica（云母）/ solid（纯净实色）。</summary>
    [JsonPropertyName("glass_mode")] public string GlassMode { get; set; } = "liquid";

    /// <summary>界面语言：zh 或 en。</summary>
    [JsonPropertyName("language")] public string Language { get; set; } = "zh";

    /// <summary>全局总开关：是否允许已接入的 AI 操作本机。</summary>
    [JsonPropertyName("global_enabled")] public bool GlobalEnabled { get; set; } = true;

    /// <summary>默认安全预设：readonly（只读）/ balanced（均衡询问）/ full（完全放开）。</summary>
    [JsonPropertyName("security_preset")] public string SecurityPreset { get; set; } = "balanced";

    /// <summary>关闭主窗口时最小化到系统托盘。</summary>
    [JsonPropertyName("minimize_to_tray")] public bool MinimizeToTray { get; set; } = true;

    /// <summary>是否启用启动时自动检查 GitHub 更新。</summary>
    [JsonPropertyName("auto_check_updates")] public bool AutoCheckUpdates { get; set; } = true;

    /// <summary>用于检查更新的 GitHub 仓库（owner/repo）。</summary>
    [JsonPropertyName("update_repo")] public string UpdateRepo { get; set; } = "Starlevin/Tenon";

    /// <summary>上次检查更新的时间。</summary>
    [JsonPropertyName("last_update_check")] public string LastUpdateCheck { get; set; } = "";

    /// <summary>忽略提示的版本号。</summary>
    [JsonPropertyName("skipped_version")] public string SkippedVersion { get; set; } = "";

    /// <summary>可选：手动指定的 Gemini 远程 MCP 永久地址（为空时自动探测 Tailscale/本地代理）。</summary>
    [JsonPropertyName("custom_remote_mcp_url")] public string CustomRemoteMcpUrl { get; set; } = "";

    /// <summary>可选：兼容旧版 pair.json 路径（留空自动探测）。</summary>
    [JsonPropertyName("legacy_pair_file")] public string LegacyPairFile { get; set; } = "";

    /// <summary>可选：兼容旧版 okuse-next 根目录（留空自动探测）。</summary>
    [JsonPropertyName("legacy_bridge_dir")] public string LegacyBridgeDir { get; set; } = "";

    /// <summary>记录用户启用的 AI 连接 ID 列表。</summary>
    [JsonPropertyName("enabled_connectors")] public List<string> EnabledConnectors { get; set; } = new() { "gemini", "muse", "antigravity" };
}

/// <summary>配置读写服务（原子写入，防止异常断电损坏）。</summary>
public static class AppConfigStore
{
    private static readonly JsonSerializerOptions JsonOpt = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static AppConfig? _cached;

    public static AppConfig Current => _cached ??= Load();

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(AppPaths.ConfigFile))
            {
                string raw = File.ReadAllText(AppPaths.ConfigFile, Encoding.UTF8).TrimStart('\uFEFF');
                var parsed = JsonSerializer.Deserialize<AppConfig>(raw, JsonOpt);
                if (parsed != null)
                {
                    _cached = parsed;
                    return parsed;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("读取 config.json 失败: " + ex.Message);
        }

        _cached = new AppConfig();
        return _cached;
    }

    public static void Save(AppConfig? config = null)
    {
        var target = config ?? Current;
        _cached = target;
        try
        {
            AppPaths.EnsureDataDir();
            string tmp = AppPaths.ConfigFile + ".new";
            File.WriteAllText(tmp, JsonSerializer.Serialize(target, JsonOpt), new UTF8Encoding(false));
            File.Move(tmp, AppPaths.ConfigFile, true);
        }
        catch (Exception ex)
        {
            AppLog.Write("保存 config.json 失败: " + ex.Message);
        }
    }

    /// <summary>导出脱敏后的配置快照（不含任何密钥与本地令牌）。</summary>
    public static string ExportSanitizedJson()
    {
        var copy = new AppConfig
        {
            ThemeMode = Current.ThemeMode,
            Language = Current.Language,
            SecurityPreset = Current.SecurityPreset,
            MinimizeToTray = Current.MinimizeToTray,
            AutoCheckUpdates = Current.AutoCheckUpdates,
            UpdateRepo = Current.UpdateRepo,
            EnabledConnectors = new List<string>(Current.EnabledConnectors)
        };
        return JsonSerializer.Serialize(copy, JsonOpt);
    }

    /// <summary>从 JSON 文本安全导入通用偏好设置。</summary>
    public static void ImportSanitizedJson(string json)
    {
        var incoming = JsonSerializer.Deserialize<AppConfig>(json.TrimStart('\uFEFF'), JsonOpt)
                       ?? throw new InvalidOperationException("配置文件内容为空或格式不正确");
        Current.ThemeMode = incoming.ThemeMode is "dark" ? "dark" : "light";
        Current.Language = incoming.Language is "en" ? "en" : "zh";
        Current.SecurityPreset = incoming.SecurityPreset is "readonly" or "balanced" or "full"
            ? incoming.SecurityPreset
            : "balanced";
        Current.MinimizeToTray = incoming.MinimizeToTray;
        Current.AutoCheckUpdates = incoming.AutoCheckUpdates;
        if (!string.IsNullOrWhiteSpace(incoming.UpdateRepo) && incoming.UpdateRepo.Contains('/'))
            Current.UpdateRepo = incoming.UpdateRepo.Trim();
        if (incoming.EnabledConnectors.Count > 0)
            Current.EnabledConnectors = incoming.EnabledConnectors;
        Save();
    }
}
