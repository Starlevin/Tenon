using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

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
/// 自动检查更新与平滑更新引擎（免 API 限流双通道）：
/// 1. 首选通道：向 https://github.com/{repo}/releases/latest 发 HEAD 请求读取 302 Location，
///    完全不消耗 api.github.com 匿名每小时 60 次限额（共享代理 IP 下绝不报 403！）
/// 2. 直接拼接标准 Release 直链下载 ZIP 与 SHA256SUMS.txt
/// 3. 备用通道：仅在需要补充更新说明或重定向失败时尝试 GitHub API（403 时静默忽略）
/// 4. 下载后校验 SHA-256，并通过独立 PowerShell 更新器等待退出后原地升级并重启
/// </summary>
public static class UpdateService
{
    private static readonly HttpClient Http = CreateClient(allowRedirect: true);
    private static readonly HttpClient NoRedirectHttp = CreateClient(allowRedirect: false);

    private static HttpClient CreateClient(bool allowRedirect)
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = allowRedirect };
        var c = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Tenon-Updater/2.3");
        return c;
    }

    public static string GetCurrentVersion()
    {
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        if (ver == null) return "2.3.1";
        return $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
    }

    /// <summary>检查指定 GitHub 仓库的最新 Release（优先免限流 302 重定向通道）。</summary>
    public static async Task<UpdateInfo> CheckAsync(string? repoOverride = null, CancellationToken ct = default)
    {
        string current = GetCurrentVersion();
        string repo = (repoOverride ?? AppConfigStore.Current.UpdateRepo).Trim().Trim('/');
        if (string.IsNullOrWhiteSpace(repo) || !repo.Contains('/'))
        {
            return new UpdateInfo { CurrentVersion = current, ErrorMessage = "更新仓库地址格式应为 owner/repo" };
        }

        // 1. 首选：免限流网页 302 重定向解析最新 tag
        string? latestTag = await ResolveLatestTagViaRedirectAsync(repo, ct).ConfigureAwait(false);
        string notes = "";
        string title = "";

        if (!string.IsNullOrWhiteSpace(latestTag))
        {
            string latestNorm = NormalizeVersion(latestTag);
            string tagForUrl = latestTag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? latestTag : $"v{latestNorm}";
            string assetName = $"Tenon-{tagForUrl}-win-x64.zip";
            string downloadUrl = $"https://github.com/{repo}/releases/download/{tagForUrl}/{assetName}";
            string checksumUrl = $"https://github.com/{repo}/releases/download/{tagForUrl}/SHA256SUMS.txt";
            string htmlUrl = $"https://github.com/{repo}/releases/tag/{tagForUrl}";

            // 尽力尝试补充更新日志（即便 API 返回 403 也绝不报错，不影响检查与升级）
            if (CompareVersions(latestNorm, current) > 0)
            {
                (title, notes) = await TryFetchNotesOptionalAsync(repo, ct).ConfigureAwait(false);
            }

            AppConfigStore.Current.LastUpdateCheck = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            AppConfigStore.Save();

            return new UpdateInfo
            {
                CurrentVersion = current,
                LatestVersion = latestNorm,
                HasUpdate = CompareVersions(latestNorm, current) > 0,
                ReleaseTitle = string.IsNullOrWhiteSpace(title) ? $"Tenon {tagForUrl}" : title,
                ReleaseNotes = notes,
                HtmlUrl = htmlUrl,
                DownloadUrl = downloadUrl,
                AssetName = assetName,
                ChecksumUrl = checksumUrl
            };
        }

        // 2. 备用：若重定向不可用再尝试 GitHub REST API
        return await CheckViaApiFallbackAsync(repo, current, ct).ConfigureAwait(false);
    }

    private static async Task<string?> ResolveLatestTagViaRedirectAsync(string repo, CancellationToken ct)
    {
        string url = $"https://github.com/{repo}/releases/latest";
        foreach (var method in new[] { HttpMethod.Head, HttpMethod.Get })
        {
            try
            {
                using var req = new HttpRequestMessage(method, url);
                using var resp = await NoRedirectHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                var loc = resp.Headers.Location?.ToString() ?? "";
                var m = Regex.Match(loc, @"/releases/tag/([^/?#]+)");
                if (m.Success)
                    return Uri.UnescapeDataString(m.Groups[1].Value);
            }
            catch (Exception ex)
            {
                AppLog.Write($"302 更新探测（{method}）失败: {ex.Message}");
            }
        }
        return null;
    }

    private static async Task<(string Title, string Notes)> TryFetchNotesOptionalAsync(string repo, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repo}/releases/latest");
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return ("", "");
            var obj = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false)) as JsonObject;
            return (LocalEngineClient.Str(obj?["name"]) ?? "", LocalEngineClient.Str(obj?["body"]) ?? "");
        }
        catch
        {
            return ("", "");
        }
    }

    private static async Task<UpdateInfo> CheckViaApiFallbackAsync(string repo, string current, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repo}/releases/latest");
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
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
            if (resp.StatusCode == System.Net.HttpStatusCode.Forbidden)
            {
                return new UpdateInfo
                {
                    CurrentVersion = current,
                    ErrorMessage = "GitHub 接口暂时限流（403），请稍后重试或切换代理节点。"
                };
            }
            resp.EnsureSuccessStatusCode();

            var obj = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false)) as JsonObject
                      ?? throw new InvalidOperationException("返回数据无法解析");
            string tag = (LocalEngineClient.Str(obj["tag_name"]) ?? "").Trim();
            string latestNorm = NormalizeVersion(tag);
            string htmlUrl = LocalEngineClient.Str(obj["html_url"]) ?? $"https://github.com/{repo}/releases";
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

            return new UpdateInfo
            {
                CurrentVersion = current,
                LatestVersion = latestNorm,
                HasUpdate = CompareVersions(latestNorm, current) > 0,
                ReleaseTitle = LocalEngineClient.Str(obj["name"]) ?? tag,
                ReleaseNotes = LocalEngineClient.Str(obj["body"]) ?? "",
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
        string safeName = string.IsNullOrWhiteSpace(info.AssetName) ? $"Tenon-{info.LatestVersion}.zip" : info.AssetName;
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

        if (!string.IsNullOrWhiteSpace(info.ChecksumUrl))
        {
            progress?.Report(("正在校验安装包完整性…", 80));
            try
            {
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
            catch (HttpRequestException)
            {
                // 若校验文件临时不可达则跳过，不阻断正常升级；哈希不匹配异常会继续上抛
            }
        }

        progress?.Report(("准备平滑更新并重启…", 95));
        string targetDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string scriptPath = Path.Combine(AppPaths.UpdatesDir, "apply-update.ps1");
        int currentPid = Environment.ProcessId;
        string exeName = "Tenon.exe";

        string ps1 = $@"
$ErrorActionPreference = 'Stop'
$pidToWait = {currentPid}
$zipPath = '{EscapePs(zipPath)}'
$targetDir = '{EscapePs(targetDir)}'
$stageDir = Join-Path $env:TEMP ('tenon-upd-' + [Guid]::NewGuid().ToString('N'))

for ($i = 0; $i -lt 40; $i++) {{
    if (-not (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue)) {{ break }}
    Start-Sleep -Milliseconds 300
}}

New-Item -ItemType Directory -Force -Path $stageDir | Out-Null
Expand-Archive -LiteralPath $zipPath -DestinationPath $stageDir -Force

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
