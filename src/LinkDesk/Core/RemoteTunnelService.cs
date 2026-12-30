using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;

namespace LinkDesk.Core;

/// <summary>远程通道探测结果。</summary>
public sealed class RemoteChannelSnapshot
{
    public bool TailscaleInstalled { get; set; }
    public bool TailscaleOnline { get; set; }
    public string TailscaleDns { get; set; } = "";
    public string TailscaleStateText { get; set; } = "未安装";
    public bool Proxy18791Online { get; set; }
    public bool Bridge18797Online { get; set; }
    public bool Muse18790Online { get; set; }
    public bool CloudflaredInstalled { get; set; }
    public bool GeminiBridgeInstalled { get; set; }
    public string DetectedGeminiMcpUrl { get; set; } = "";
    public string DetectedMuseBaseUrl { get; set; } = "";
}

/// <summary>远程通道与服务健康探测 / 轻量修复服务。</summary>
public static class RemoteTunnelService
{
    private static readonly HttpClient ProbeHttp = new() { Timeout = TimeSpan.FromSeconds(12) };
    private static DateTime _lastTsProbeUtc = DateTime.MinValue;
    private static (bool Installed, bool Online, string Dns, string StateText) _cachedTs;

    public static async Task<RemoteChannelSnapshot> InspectAsync()
    {
        var snap = new RemoteChannelSnapshot();

        var tTs = ProbeTailscaleAsync();
        var tBridge = ProbeTcpHttpAsync("http://127.0.0.1:18797/health");
        var tMuse = ProbePortListeningAsync(18790);
        var tProxy = ProbePortListeningAsync(18791);
        var tCf = Task.Run(CheckCloudflared);

        await Task.WhenAll(tTs, tBridge, tMuse, tProxy, tCf).ConfigureAwait(false);

        (snap.TailscaleInstalled, snap.TailscaleOnline, snap.TailscaleDns, snap.TailscaleStateText) = tTs.Result;
        snap.Bridge18797Online = tBridge.Result;
        snap.Muse18790Online = tMuse.Result;
        snap.Proxy18791Online = tProxy.Result;
        snap.CloudflaredInstalled = tCf.Result;
        snap.GeminiBridgeInstalled = File.Exists(Path.Combine(AppPaths.GeminiBridgeDir, "install", "bin", "gemini-bridge.exe"));

        if (!string.IsNullOrWhiteSpace(AppConfigStore.Current.CustomRemoteMcpUrl))
        {
            snap.DetectedGeminiMcpUrl = AppConfigStore.Current.CustomRemoteMcpUrl.Trim();
        }
        else if (!string.IsNullOrWhiteSpace(snap.TailscaleDns))
        {
            string? secret = TryReadKnownProxySecret();
            if (!string.IsNullOrEmpty(secret))
                snap.DetectedGeminiMcpUrl = $"https://{snap.TailscaleDns}:10000/{secret}/mcp";
            snap.DetectedMuseBaseUrl = $"https://{snap.TailscaleDns}:8443";
        }
        else
        {
            snap.DetectedMuseBaseUrl = "http://127.0.0.1:18797";
        }

        return snap;
    }

    private static async Task<(bool Installed, bool Online, string Dns, string StateText)> ProbeTailscaleAsync()
    {
        if ((DateTime.UtcNow - _lastTsProbeUtc) < TimeSpan.FromSeconds(30) && _cachedTs.Installed)
            return _cachedTs;

        return await Task.Run(() =>
        {
            try
            {
                string exe = @"C:\Program Files\Tailscale\tailscale.exe";
                if (!File.Exists(exe)) exe = "tailscale";
                var psi = new ProcessStartInfo(exe, "status --json")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8
                };
                using var proc = Process.Start(psi);
                if (proc == null) return (false, false, "", "未运行");
                string outp = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(6000);
                if (proc.ExitCode != 0 || string.IsNullOrWhiteSpace(outp))
                    return (true, false, "", "未登录或离线");
                var o = JsonNode.Parse(outp) as JsonObject;
                string state = LocalEngineClient.Str(o?["BackendState"]) ?? "";
                string dns = (LocalEngineClient.Str(o?["Self"]?["DNSName"]) ?? "").TrimEnd('.');
                bool online = string.Equals(state, "Running", StringComparison.OrdinalIgnoreCase);
                _cachedTs = (true, online, dns, online ? "永久域名在线" : state);
                _lastTsProbeUtc = DateTime.UtcNow;
                return _cachedTs;
            }
            catch
            {
                return (false, false, "", "未安装");
            }
        }).ConfigureAwait(false);
    }

    private static async Task<bool> ProbeTcpHttpAsync(string url)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                using var resp = await ProbeHttp.GetAsync(url).ConfigureAwait(false);
                if (resp.IsSuccessStatusCode) return true;
            }
            catch { }
            if (attempt == 0) await Task.Delay(300).ConfigureAwait(false);
        }
        return false;
    }

    private static async Task<bool> ProbePortListeningAsync(int port)
    {
        return await Task.Run(() =>
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    using var tcp = new System.Net.Sockets.TcpClient();
                    var ar = tcp.BeginConnect("127.0.0.1", port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(TimeSpan.FromMilliseconds(1200));
                    if (ok && tcp.Connected)
                    {
                        tcp.EndConnect(ar);
                        return true;
                    }
                }
                catch { }
                if (attempt == 0) Thread.Sleep(250);
            }
            return false;
        }).ConfigureAwait(false);
    }

    private static bool CheckCloudflared()
    {
        if (File.Exists(Path.Combine(AppPaths.GeminiBridgeDir, "install", "bin", "cloudflared.exe")))
            return true;
        try
        {
            var psi = new ProcessStartInfo("where.exe", "cloudflared")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            string s = p.StandardOutput.ReadToEnd();
            p.WaitForExit(1500);
            return p.ExitCode == 0 && !string.IsNullOrWhiteSpace(s);
        }
        catch { return false; }
    }

    /// <summary>尝试查找用户本机已生成的代理密钥路径（不打印到日志）。</summary>
    private static string? TryReadKnownProxySecret()
    {
        string localSecret = Path.Combine(AppPaths.DataDir, "proxy_secret.txt");
        if (File.Exists(localSecret))
        {
            string s = File.ReadAllText(localSecret).Trim();
            if (s.Length >= 16) return s;
        }

        // 兼容查找本机已有 Antigravity 创建的 okuse_proxy_secret.txt
        try
        {
            string brainDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".gemini", "antigravity", "brain");
            if (Directory.Exists(brainDir))
            {
                foreach (string file in Directory.EnumerateFiles(brainDir, "okuse_proxy_secret.txt", SearchOption.AllDirectories).Take(3))
                {
                    string s = File.ReadAllText(file).Trim();
                    if (s.Length >= 16) return s;
                }
            }
        }
        catch { }
        return null;
    }

    /// <summary>尝试拉起本机计划任务。</summary>
    public static bool RunScheduledTask(string taskName)
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", $"/Run /TN \"{taskName}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(3000);
            return p != null && p.ExitCode == 0;
        }
        catch { return false; }
    }

    /// <summary>开机自启开关（写入 HKCU Run）。</summary>
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "Tenon";

    public static bool IsAutoStartEnabled()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, false);
            return key?.GetValue(RunValue) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch { return false; }
    }

    public static void SetAutoStart(bool enabled)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true)
                        ?? Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey, true);
        if (enabled)
        {
            string exe = Path.Combine(AppContext.BaseDirectory, "Tenon.exe");
            key.SetValue(RunValue, $"\"{exe}\" --tray");
        }
        else
        {
            key.DeleteValue(RunValue, false);
        }
    }

    /// <summary>启动 Gemini Bridge 桌面端（若已安装）。</summary>
    public static bool LaunchGeminiBridge()
    {
        string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Gemini Bridge.lnk");
        if (File.Exists(lnk))
        {
            Process.Start(new ProcessStartInfo(lnk) { UseShellExecute = true });
            return true;
        }
        string exe = Path.Combine(AppPaths.GeminiBridgeDir, "install", "bin", "gemini-bridge.exe");
        if (File.Exists(exe))
        {
            Process.Start(new ProcessStartInfo(exe, "app") { UseShellExecute = true });
            return true;
        }
        return false;
    }

    /// <summary>打开本机旧版 okuse-next 网页端或启动桥接脚本。</summary>
    public static bool StartLegacyBridgeIfPresent()
    {
        string? root = AppPaths.ResolveBridgeRootDir();
        if (string.IsNullOrEmpty(root)) return false;
        string ps1 = Path.Combine(root, "deploy", "start-prod.ps1");
        if (!File.Exists(ps1)) return false;
        Process.Start(new ProcessStartInfo("powershell.exe",
            $"-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{ps1}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = root
        });
        return true;
    }

    /// <summary>一键修复常见本机服务（触发计划任务 + 可选拉起桥接）。</summary>
    public static async Task<string> RepairAllAsync()
    {
        var actions = new List<string>();
        if (RunScheduledTask("OK Use MCP")) actions.Add("已触发本机操作引擎");
        if (RunScheduledTask("OkUseGeminiProxy")) actions.Add("已拉起 Gemini 永久代理");
        await Task.Delay(1200).ConfigureAwait(false);
        var snap = await InspectAsync().ConfigureAwait(false);
        if (!snap.Bridge18797Online && StartLegacyBridgeIfPresent())
            actions.Add("已尝试启动 Muse 桥接服务");
        string summary = actions.Count > 0 ? string.Join("，", actions) : "已执行健康检查（未发现可自动拉起的托管任务）";
        AppLog.Write("手动修复连接: " + summary);
        return summary;
    }
}
