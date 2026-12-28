namespace LinkDesk.Core;

/// <summary>
/// 统一路径解析器：默认使用独立标准目录 %APPDATA%\LinkDesk，
/// 同时自动探测本机既有的 ok-use、okuse-next、pair.json 与代理配置以实现无损兼容。
/// </summary>
public static class AppPaths
{
    /// <summary>LinkDesk 独立配置与数据根目录。</summary>
    public static string DataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LinkDesk");

    /// <summary>LinkDesk 配置文件路径。</summary>
    public static string ConfigFile => Path.Combine(DataDir, "config.json");

    /// <summary>LinkDesk 设备列表文件路径。</summary>
    public static string DevicesFile => Path.Combine(DataDir, "devices.json");

    /// <summary>LinkDesk 运行日志路径。</summary>
    public static string AppLogFile => Path.Combine(DataDir, "linkdesk.log");

    /// <summary>LinkDesk 独立令牌文件路径（仅存储 SHA-256 哈希）。</summary>
    public static string DefaultTokensFile => Path.Combine(DataDir, "tokens.json");

    /// <summary>LinkDesk 独立访问策略文件路径。</summary>
    public static string DefaultPolicyFile => Path.Combine(DataDir, "access-policy.json");

    /// <summary>LinkDesk 独立审批记录文件路径。</summary>
    public static string DefaultApprovalsFile => Path.Combine(DataDir, "approvals.json");

    /// <summary>LinkDesk 独立配对文件路径。</summary>
    public static string DefaultPairFile => Path.Combine(DataDir, "pair.json");

    /// <summary>LinkDesk 自动更新下载缓存目录。</summary>
    public static string UpdatesDir => Path.Combine(DataDir, "updates");

    /// <summary>本机 ok-use MCP 服务配置目录（标准路径）。</summary>
    public static string OkUseDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ok-use");

    /// <summary>本机 Gemini Bridge 安装目录（可选兼容）。</summary>
    public static string GeminiBridgeDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GeminiBridge");

    /// <summary>解析当前生效的 pair.json 路径：优先用户自定义，其次兼容旧版，最后落在独立标准目录。</summary>
    public static string ResolvePairFile()
    {
        var cfg = AppConfigStore.Current;
        if (!string.IsNullOrWhiteSpace(cfg.LegacyPairFile) && File.Exists(cfg.LegacyPairFile))
            return cfg.LegacyPairFile;

        if (File.Exists(DefaultPairFile))
            return DefaultPairFile;

        // 兼容旧版 ok-use Muse 常见路径（仅在本机确实存在时自动挂载）
        foreach (string candidate in FindLegacyPairCandidates())
        {
            if (File.Exists(candidate))
                return candidate;
        }
        return DefaultPairFile;
    }

    /// <summary>解析当前生效的 okuse-next 数据目录（若本机未安装旧版则返回独立 DataDir）。</summary>
    public static string ResolveBridgeDataDir()
    {
        var cfg = AppConfigStore.Current;
        if (!string.IsNullOrWhiteSpace(cfg.LegacyBridgeDir))
        {
            string d = Path.Combine(cfg.LegacyBridgeDir, "data");
            if (Directory.Exists(d)) return d;
        }

        foreach (string root in FindLegacyBridgeRootCandidates())
        {
            string d = Path.Combine(root, "data");
            if (Directory.Exists(d)) return d;
        }
        return DataDir;
    }

    /// <summary>解析当前生效的 okuse-next 根目录（若存在）。</summary>
    public static string? ResolveBridgeRootDir()
    {
        var cfg = AppConfigStore.Current;
        if (!string.IsNullOrWhiteSpace(cfg.LegacyBridgeDir) && File.Exists(Path.Combine(cfg.LegacyBridgeDir, "server.py")))
            return cfg.LegacyBridgeDir;

        foreach (string root in FindLegacyBridgeRootCandidates())
        {
            if (File.Exists(Path.Combine(root, "server.py")))
                return root;
        }
        return null;
    }

    /// <summary>查找旧版 pair.json 候选路径（不硬编码盘符依赖，新电脑找不到直接走默认独立路径）。</summary>
    private static IEnumerable<string> FindLegacyPairCandidates()
    {
        string userProf = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Path.Combine(userProf, "AppData", "Roaming", "ok-use-muse", "pair.json");
        yield return Path.Combine(AppContext.BaseDirectory, "pair.json");
        foreach (var drv in new[] { "E:", "D:", "C:" })
        {
            yield return drv + @"\greensoft\清寒OKUse\pair.json";
        }
    }

    /// <summary>查找旧版 okuse-next 根目录候选路径。</summary>
    private static IEnumerable<string> FindLegacyBridgeRootCandidates()
    {
        string baseTrim = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string? parent = Path.GetDirectoryName(baseTrim);
        if (!string.IsNullOrEmpty(parent))
            yield return Path.Combine(parent, "okuse-next");

        foreach (var drv in new[] { "E:", "D:", "C:" })
        {
            yield return drv + @"\greensoft\ok-useMUSE\okuse-next";
        }
    }

    /// <summary>确保独立数据目录存在。</summary>
    public static void EnsureDataDir()
    {
        Directory.CreateDirectory(DataDir);
    }

    /// <summary>检测旧版数据目录是否存在，便于在设置中提示无损导入。</summary>
    public static bool HasLegacyInstallation()
    {
        return ResolveBridgeRootDir() != null || FindLegacyPairCandidates().Any(File.Exists);
    }
}

/// <summary>轻量本地日志记录器。</summary>
public static class AppLog
{
    private static readonly object Gate = new();

    public static void Write(string message)
    {
        try
        {
            AppPaths.EnsureDataDir();
            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}";
            lock (Gate)
            {
                // 超过 2 MB 自动轮转，避免日志无限增长
                if (File.Exists(AppPaths.AppLogFile) && new FileInfo(AppPaths.AppLogFile).Length > 2 * 1024 * 1024)
                {
                    string prev = AppPaths.AppLogFile + ".old";
                    File.Move(AppPaths.AppLogFile, prev, true);
                }
                File.AppendAllText(AppPaths.AppLogFile, line, new System.Text.UTF8Encoding(false));
            }
        }
        catch { }
    }
}
