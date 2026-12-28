using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LinkDesk.Core;

/// <summary>可接入电脑的 AI 客户端描述。</summary>
public sealed class AiConnectorItem
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Tagline { get; init; }
    public required string Category { get; init; } // cloud / desktop / ide
    public required bool InstalledOrDetected { get; set; }
    public required bool Connected { get; set; }
    public required string StatusText { get; set; }
    public required string SetupHint { get; init; }
    public required string CopySnippet { get; set; }
    public string? ConfigFilePath { get; init; }
    public bool SupportsAutoWrite { get; init; }
}

/// <summary>
/// AI 连接中枢：自动检测本机已安装的各类 AI 客户端（Gemini、Muse、Claude、Codex、Cursor、Antigravity 等），
/// 生成标准接入配置，并在用户明确确认后无损写入本地配置文件（自动备份原文件）。
/// </summary>
public static class AiConnectorService
{
    public static List<AiConnectorItem> BuildCatalog(bool engineOnline, RemoteChannelSnapshot snap)
    {
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string okUseExe = Path.Combine(user, ".local", "bin", "ok-use.exe");
        string stdioSnippet = BuildStdioMcpJson(File.Exists(okUseExe) ? okUseExe : "ok-use");

        string geminiUrl = string.IsNullOrWhiteSpace(snap.DetectedGeminiMcpUrl)
            ? "（配置 Tailscale 永久地址或临时隧道后自动生成）"
            : snap.DetectedGeminiMcpUrl;

        string museUrl = string.IsNullOrWhiteSpace(snap.DetectedMuseBaseUrl)
            ? "http://127.0.0.1:18797"
            : snap.DetectedMuseBaseUrl;

        string claudeDesktopCfg = Path.Combine(appData, "Claude", "claude_desktop_config.json");
        string cursorCfg = Path.Combine(user, ".cursor", "mcp.json");
        string windsurfCfg = Path.Combine(user, ".codeium", "windsurf", "mcp_config.json");
        string agyCfg = Path.Combine(user, ".gemini", "antigravity", "mcp_config.json");
        string codexCfg = Path.Combine(user, ".codex", "config.toml");

        bool hasGeminiApp = File.Exists(Path.Combine(localAppData, "Google", "Gemini", "Gemini.exe"));
        bool hasClaudeCfg = File.Exists(claudeDesktopCfg) || Directory.Exists(Path.GetDirectoryName(claudeDesktopCfg)!);
        bool hasCursor = Directory.Exists(Path.Combine(user, ".cursor"));
        bool hasWindsurf = Directory.Exists(Path.Combine(user, ".codeium", "windsurf"));
        bool hasAgy = Directory.Exists(Path.Combine(user, ".gemini", "antigravity"));
        bool hasCodex = File.Exists(codexCfg) || Directory.Exists(Path.Combine(user, ".codex"));

        bool geminiConnected = snap.Proxy18791Online && snap.TailscaleOnline && !string.IsNullOrWhiteSpace(snap.DetectedGeminiMcpUrl);
        bool museConnected = snap.Muse18790Online || snap.Bridge18797Online;

        return new List<AiConnectorItem>
        {
            new()
            {
                Id = "gemini",
                Name = "Gemini 网页与桌面端",
                Tagline = "通过远程 MCP 直接操控本机与文件",
                Category = "cloud",
                InstalledOrDetected = hasGeminiApp || geminiConnected || snap.GeminiBridgeInstalled,
                Connected = geminiConnected,
                StatusText = geminiConnected ? "永久链接在线" : (snap.GeminiBridgeInstalled ? "已装 Bridge" : "待配置"),
                SetupHint = "在 Gemini 网页端打开「自定义 → 关联应用 → 添加自定义」，粘贴下面的永久 HTTPS 地址即可（Client ID/Secret 留空）。",
                CopySnippet = geminiUrl
            },
            new()
            {
                Id = "muse",
                Name = "Muse",
                Tagline = "手机与网页端协同控制电脑与后台桌面",
                Category = "cloud",
                InstalledOrDetected = museConnected || AppPaths.ResolveBridgeRootDir() != null,
                Connected = museConnected,
                StatusText = snap.Muse18790Online && snap.Bridge18797Online ? "双通道在线"
                    : (museConnected ? "在线" : "未连接"),
                SetupHint = "使用下面的地址连接到 Muse 或手机控制面板，并通过安全令牌保护你的电脑。",
                CopySnippet = museUrl
            },
            new()
            {
                Id = "antigravity",
                Name = "Google Antigravity",
                Tagline = "本机 IDE 智能体直连电脑操作工具",
                Category = "ide",
                InstalledOrDetected = hasAgy,
                Connected = hasAgy && engineOnline && ConfigContainsOkUse(agyCfg),
                StatusText = hasAgy && ConfigContainsOkUse(agyCfg) ? "已接入" : (hasAgy ? "可一键接入" : "未检测到"),
                SetupHint = "点击「一键写入配置」自动将本机引擎添加到 Antigravity，或手动复制下方 JSON 片段。",
                CopySnippet = stdioSnippet,
                ConfigFilePath = agyCfg,
                SupportsAutoWrite = true
            },
            new()
            {
                Id = "claude",
                Name = "Claude Desktop / Code",
                Tagline = "让 Claude 直接读写本地项目并执行操作",
                Category = "desktop",
                InstalledOrDetected = hasClaudeCfg,
                Connected = ConfigContainsOkUse(claudeDesktopCfg) || File.Exists(Path.Combine(user, ".claude.json")) && ConfigContainsOkUse(Path.Combine(user, ".claude.json")),
                StatusText = ConfigContainsOkUse(claudeDesktopCfg) ? "已接入" : (hasClaudeCfg ? "可一键接入" : "未检测到"),
                SetupHint = "点击「一键写入配置」自动合并到 Claude Desktop 配置（保留已有其他工具，写入前自动备份）。",
                CopySnippet = stdioSnippet,
                ConfigFilePath = claudeDesktopCfg,
                SupportsAutoWrite = true
            },
            new()
            {
                Id = "codex",
                Name = "OpenAI Codex",
                Tagline = "为 Codex CLI 与桌面端接入本机能力",
                Category = "ide",
                InstalledOrDetected = hasCodex,
                Connected = File.Exists(codexCfg) && File.ReadAllText(codexCfg).Contains("ok-use", StringComparison.OrdinalIgnoreCase),
                StatusText = hasCodex && File.Exists(codexCfg) && File.ReadAllText(codexCfg).Contains("ok-use", StringComparison.OrdinalIgnoreCase)
                    ? "已接入"
                    : (hasCodex ? "待配置" : "未检测到"),
                SetupHint = "复制下面的 TOML 配置块粘贴到 ~/.codex/config.toml 中即可完成接入。",
                CopySnippet = $"[mcp_servers.ok-use]\ncommand = \"{(File.Exists(okUseExe) ? okUseExe : "ok-use").Replace("\\", "\\\\")}\"\nargs = []",
                ConfigFilePath = codexCfg
            },
            new()
            {
                Id = "cursor",
                Name = "Cursor",
                Tagline = "让编辑器内 AI 具备截图与桌面验证能力",
                Category = "ide",
                InstalledOrDetected = hasCursor,
                Connected = ConfigContainsOkUse(cursorCfg),
                StatusText = ConfigContainsOkUse(cursorCfg) ? "已接入" : (hasCursor ? "可一键接入" : "未检测到"),
                SetupHint = "点击「一键写入配置」自动写入 Cursor 的 MCP 配置文件。",
                CopySnippet = stdioSnippet,
                ConfigFilePath = cursorCfg,
                SupportsAutoWrite = true
            },
            new()
            {
                Id = "windsurf",
                Name = "Windsurf",
                Tagline = "为 Windsurf 接入本机桌面与窗口工具",
                Category = "ide",
                InstalledOrDetected = hasWindsurf,
                Connected = ConfigContainsOkUse(windsurfCfg),
                StatusText = ConfigContainsOkUse(windsurfCfg) ? "已接入" : (hasWindsurf ? "可一键接入" : "未检测到"),
                SetupHint = "点击「一键写入配置」自动合并到 Windsurf 配置。",
                CopySnippet = stdioSnippet,
                ConfigFilePath = windsurfCfg,
                SupportsAutoWrite = true
            },
            new()
            {
                Id = "custom",
                Name = "任意 MCP 客户端",
                Tagline = "兼容 ChatGPT、Cherry Studio、Open WebUI 等",
                Category = "cloud",
                InstalledOrDetected = true,
                Connected = engineOnline,
                StatusText = engineOnline ? "本机就绪" : "等待引擎",
                SetupHint = "本地软件使用下方 JSON 配置；云端网页 AI 使用远程 HTTPS 地址。",
                CopySnippet = stdioSnippet
            }
        };
    }

    private static string BuildStdioMcpJson(string commandPath)
    {
        var obj = new JsonObject
        {
            ["mcpServers"] = new JsonObject
            {
                ["ok-use"] = new JsonObject
                {
                    ["command"] = commandPath,
                    ["args"] = new JsonArray()
                }
            }
        };
        return obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static bool ConfigContainsOkUse(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            return File.ReadAllText(path).Contains("\"ok-use\"", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>无损合并 ok-use 条目到 JSON 格式的 mcpServers 配置文件，并自动保留 .bak 备份。</summary>
    public static void AutoWriteJsonConfig(string targetPath)
    {
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string okUseExe = Path.Combine(user, ".local", "bin", "ok-use.exe");
        string cmd = File.Exists(okUseExe) ? okUseExe : "ok-use";

        string? dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        JsonObject root = new();
        if (File.Exists(targetPath))
        {
            string existing = File.ReadAllText(targetPath, Encoding.UTF8).TrimStart('\uFEFF');
            File.Copy(targetPath, targetPath + ".bak", true);
            if (!string.IsNullOrWhiteSpace(existing))
                root = JsonNode.Parse(existing) as JsonObject ?? new JsonObject();
        }

        if (root["mcpServers"] is not JsonObject servers)
        {
            servers = new JsonObject();
            root["mcpServers"] = servers;
        }

        servers["ok-use"] = new JsonObject
        {
            ["command"] = cmd,
            ["args"] = new JsonArray()
        };

        PairStore.WriteAtomic(targetPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        AppLog.Write($"已一键写入 MCP 配置：{targetPath}");
    }
}
