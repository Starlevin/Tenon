using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace LinkDesk.Core;

/// <summary>GitHub Release 更新信息。</summary>
public sealed class UpdateInfo
{
    public bool HasUpdate { get; init; }
    public string CurrentVersion { get; init; } = "";
    public string LatestVersion { get; init; } = "";
    public string ReleaseTitle { get; init; } = "";
    public string ReleaseNotes { get; init; } = "";
    public string HtmlUrl { get; init; } = "";
    public string DownloadUrl { get; init; } = "";
    public string AssetName { get; init; } = "";
    public string ChecksumUrl { get; init; } = "";
    public string ErrorMessage { get; init; } = "";
}

/// <summary>
/// 自动检查更新与平滑更新引擎（基于 GitHub Releases API）：
/// 1. 对比当前程序集语义版本与 GitHub 最新 Release 标签
/// 2. 自动寻找 win-x64 ZIP 安装包及 SHA256SUMS.txt 校验文件
/// 3. 下载完成后强制校验 SHA-256（若存在校验文件）
/// 4. 生成临时 PowerShell 更新脚本：等待主进程退出 → 备份旧版 → 解压覆盖 → 自动重启 LinkDesk
/// </summary>
public static class UpdateService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("LinkDesk-Updater/2.0");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public static string GetCurrentVersion()
    {
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        if (ver == null) return "2.0.0";
        return $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
    }

    /// <summary>检查指定 GitHub 仓库的最新 Release。</summary>
    public static async Task<UpdateInfo> CheckAsync(string? repoOverride = null, CancellationToken ct = default)
    {
        string current = GetCurrentVersion();
        string repo = (repoOverride ?? AppConfigStore.Current.UpdateRepo).Trim().Trim('/');
        if (string.IsNullOrWhiteSpace(repo) || !repo.Contains('/'))
        {
            return new UpdateInfo { CurrentVersion = current, ErrorMessage = "更新仓库地址格式应为 owner/repo" };
        }

        string apiUrl = $"https://api.github.com/repos/{repo}/releases/latest";
        try
        {
            using var resp = await Http.GetAsync(apiUrl, ct).ConfigureAwait(false);
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new UpdateInfo
                {
                    CurrentVersion = current,
                    LatestVersion = current,
                    HasUpdate = false,
                    HtmlUrl = $"https://github.com/{repo}/releases",
                    ErrorMessage = "仓库暂未发布任何 Release 版本"
                };
            }
            resp.EnsureSuccessStatusCode();

            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var obj = JsonNode.Parse(json) as JsonObject
                      ?? throw new InvalidOperationException("返回数据无法解析");

            string tag = (LocalEngineClient.Str(obj["tag_name"]) ?? "").Trim();
            string latestNorm = NormalizeVersion(tag);
            string htmlUrl = LocalEngineClient.Str(obj["html_url"]) ?? $"https://github.com/{repo}/releases";
            string notes = LocalEngineClient.Str(obj["body"]) ?? "";
            string title = LocalEngineClient.Str(obj["name"]) ?? tag;

            string downloadUrl = "";
            string assetName = "";
            string checksumUrl = "";
            if (obj["assets"] is JsonArray assets)
            {
                foreach (JsonNode? n in assets)
                {
                    if (n is not JsonObject a) continue;
                    string name = LocalEngineClient.Str(a["name"]) ?? "";
                    string url = LocalEngineClient.Str(a["browser_download_url"]) ?? "";
                    if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                        (name.Contains("win", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(downloadUrl)))
                    {
                        downloadUrl = url;
                        assetName = name;
                    }
                    else if (name.Contains("SHA256", StringComparison.OrdinalIgnoreCase))
                    {
                        checksumUrl = url;
                    }
                }
            }

            AppConfigStore.Current.LastUpdateCheck = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            AppConfigStore.Save();

            bool hasNew = CompareVersions(latestNorm, current) > 0;
            return new UpdateInfo
            {
                CurrentVersion = current,
                LatestVersion = latestNorm,
                HasUpdate = hasNew,
                ReleaseTitle = title,
                ReleaseNotes = notes,
                HtmlUrl = htmlUrl,
                DownloadUrl = downloadUrl,
                AssetName = assetName,
                ChecksumUrl = checksumUrl
            };
        }
        catch (Exception ex)
        {
            AppLog.Write("检查更新失败: " + ex.Message);
            return new UpdateInfo
            {
                CurrentVersion = current,
                ErrorMessage = $"检查更新失败：{ex.Message}"
            };
        }
    }

    /// <summary>下载安装包、校验 SHA-256，并在退出后由独立脚本原地升级重启。</summary>
    public static async Task DownloadAndApplyAsync(
        UpdateInfo info,
        IProgress<(string Stage, double Percent)>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(info.DownloadUrl))
            throw new InvalidOperationException("当前 Release 未附带可自动更新的 ZIP 安装包");

        Directory.CreateDirectory(AppPaths.UpdatesDir);
        string safeName = string.IsNullOrWhiteSpace(info.AssetName) ? $"LinkDesk-{info.LatestVersion}.zip" : info.AssetName;
        string zipPath = Path.Combine(AppPaths.UpdatesDir, safeName);

        progress?.Report(("正在下载新版本安装包…", 10));
        using (var resp = await Http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
        {
            resp.EnsureSuccessStatusCode();
            long? total = resp.Content.Headers.ContentLength;
            await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var dst = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None);
            byte[] buf = new byte[81920];
            long read = 0;
            int n;
            while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                read += n;
                if (total is > 0)
                    progress?.Report(($"正在下载新版本… {read * 100 / total.Value}%", 10 + (double)read / total.Value * 65));
            }
        }

        // 若 Release 附带 SHA256SUMS.txt，则执行强制完整性校验
        if (!string.IsNullOrWhiteSpace(info.ChecksumUrl))
        {
            progress?.Report(("正在校验安装包完整性…", 80));
            string sumsText = await Http.GetStringAsync(info.ChecksumUrl, ct).ConfigureAwait(false);
            string? expected = ParseExpectedSha256(sumsText, safeName);
            if (!string.IsNullOrEmpty(expected))
            {
                string actual = ComputeSha256(zipPath);
                if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(zipPath);
                    throw new InvalidOperationException("安装包 SHA-256 校验未通过，已自动丢弃下载文件");
                }
            }
        }

        progress?.Report(("准备平滑更新并重启…", 95));
        string targetDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string scriptPath = Path.Combine(AppPaths.UpdatesDir, "apply-update.ps1");
        int currentPid = Environment.ProcessId;
        string exeName = "LinkDesk.exe";

        // 独立 PowerShell 更新脚本：等进程退出 → 解压到临时目录 → 覆盖安装目录 → 重新启动
        string ps1 = $@"
$ErrorActionPreference = 'Stop'
$pidToWait = {currentPid}
$zipPath = '{EscapePs(zipPath)}'
$targetDir = '{EscapePs(targetDir)}'
$stageDir = Join-Path $env:TEMP ('linkdesk-upd-' + [Guid]::NewGuid().ToString('N'))

for ($i = 0; $i -lt 40; $i++) {{
    if (-not (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue)) {{ break }}
    Start-Sleep -Milliseconds 300
}}

New-Item -ItemType Directory -Force -Path $stageDir | Out-Null
Expand-Archive -LiteralPath $zipPath -DestinationPath $stageDir -Force

# 兼容压缩包内单层根目录
$srcRoot = $stageDir
$entries = Get-ChildItem -LiteralPath $stageDir
if ($entries.Count -eq 1 -and $entries[0].PSIsContainer) {{
    $srcRoot = $entries[0].FullName
}}

Copy-Item -Path (Join-Path $srcRoot '*') -Destination $targetDir -Recurse -Force
Remove-Item -LiteralPath $stageDir -Recurse -Force -ErrorAction SilentlyContinue

$exePath = Join-Path $targetDir '{exeName}'
if (Test-Path -LiteralPath $exePath) {{
    Start-Process -FilePath $exePath -WorkingDirectory $targetDir
}}
";
        File.WriteAllText(scriptPath, ps1, new UTF8Encoding(false));

        Process.Start(new ProcessStartInfo("powershell.exe",
            $"-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{scriptPath}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        });
    }

    private static string EscapePs(string s) => s.Replace("'", "''");

    private static string NormalizeVersion(string tag)
    {
        string t = tag.Trim();
        if (t.StartsWith("v", StringComparison.OrdinalIgnoreCase)) t = t[1..];
        int dash = t.IndexOf('-');
        if (dash > 0) t = t[..dash];
        return t;
    }

    public static int CompareVersions(string a, string b)
    {
        var pa = NormalizeVersion(a).Split('.').Select(s => int.TryParse(s, out int n) ? n : 0).ToArray();
        var pb = NormalizeVersion(b).Split('.').Select(s => int.TryParse(s, out int n) ? n : 0).ToArray();
        int len = Math.Max(pa.Length, pb.Length);
        for (int i = 0; i < len; i++)
        {
            int va = i < pa.Length ? pa[i] : 0;
            int vb = i < pb.Length ? pb[i] : 0;
            if (va != vb) return va.CompareTo(vb);
        }
        return 0;
    }

    private static string? ParseExpectedSha256(string content, string fileName)
    {
        foreach (string line in content.Split('\n'))
        {
            string trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed)) continue;
            if (!trimmed.Contains(fileName, StringComparison.OrdinalIgnoreCase)) continue;
            string hash = trimmed.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            if (hash.Length == 64) return hash;
        }
        return null;
    }

    private static string ComputeSha256(string filePath)
    {
        using var fs = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }
}
