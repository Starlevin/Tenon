namespace LinkDesk.Core;

/// <summary>把底层工具名和日志行翻译成普通用户看得懂的中文活动描述。</summary>
public static class ActivityFormatter
{
    public sealed record ActivityEntry(string Time, string Title, string Source, bool Success, string Raw);

    private static readonly Dictionary<string, string> ToolMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["status"] = "检查了电脑连接状态",
        ["get_status"] = "检查了电脑连接状态",
        ["tools"] = "同步了可用功能列表",
        ["screenshot"] = "查看了当前屏幕画面",
        ["list_windows"] = "查看了打开的窗口",
        ["inspect_window"] = "检查了窗口界面内容",
        ["window_action"] = "切换或调整了窗口",
        ["list_processes"] = "查看了正在运行的软件",
        ["kill_process"] = "结束了某个程序",
        ["launch"] = "启动了本地程序",
        ["click"] = "在屏幕上执行了点击",
        ["double_click"] = "在屏幕上双击了目标",
        ["type_text"] = "输入了文字内容",
        ["key"] = "按下了快捷键",
        ["scroll"] = "滚动了画面",
        ["clipboard_read"] = "读取了剪贴板",
        ["clipboard_write"] = "写入了剪贴板",
        ["read_file"] = "读取了文件",
        ["write_file"] = "保存了文件",
        ["edit_file"] = "修改了文件内容",
        ["edit_project"] = "批量修改了项目文件",
        ["search_project"] = "搜索了项目文件",
        ["list_directory"] = "浏览了文件夹",
        ["run_command"] = "运行了本机命令",
        ["start_job"] = "启动了后台任务",
        ["job_output"] = "查看了任务输出",
        ["stop_job"] = "停止了后台任务",
        ["find_elements"] = "查找了界面按钮",
        ["element_action"] = "点击了界面控件",
        ["private_desktop"] = "在独立后台桌面执行了操作"
    };

    /// <summary>读取最近活动（自动兼容 okuse-next audit.log 与 LinkDesk 本地日志）。</summary>
    public static List<ActivityEntry> ReadRecent(int maxCount = 50)
    {
        var result = new List<ActivityEntry>();
        string auditPath = Path.Combine(AppPaths.ResolveBridgeDataDir(), "audit.log");
        if (File.Exists(auditPath))
        {
            foreach (string line in ReadTailLines(auditPath, maxCount * 2))
            {
                var entry = ParseAuditLine(line);
                if (entry != null) result.Add(entry);
            }
        }

        // 若无桥接审计日志，则回退显示 LinkDesk 自己的关键事件
        if (result.Count == 0 && File.Exists(AppPaths.AppLogFile))
        {
            foreach (string line in ReadTailLines(AppPaths.AppLogFile, maxCount))
            {
                string trimmed = line.Trim();
                if (trimmed.Length < 22 || trimmed[0] != '[') continue;
                int close = trimmed.IndexOf(']');
                if (close <= 1) continue;
                string ts = trimmed[1..close];
                string timePart = ts.Length >= 19 ? ts[11..19] : ts;
                string msg = Redact(trimmed[(close + 1)..].Trim());
                bool ok = !msg.Contains("失败") && !msg.Contains("异常") && !msg.Contains("错误");
                result.Add(new ActivityEntry(timePart, msg, "LinkDesk", ok, trimmed));
            }
        }

        result.Reverse();
        return result.Take(maxCount).ToList();
    }

    private static ActivityEntry? ParseAuditLine(string raw)
    {
        string line = raw.Trim();
        if (line.Length == 0) return null;

        // 常见格式：2026-12-29 01:02:03 | op | status | label  或空白分隔
        string time = "—";
        string op = "";
        bool ok = true;
        string source = "已连接 AI";

        if (line.Contains('|'))
        {
            var parts = line.Split('|').Select(p => p.Trim()).ToArray();
            if (parts.Length >= 2)
            {
                time = ExtractTime(parts[0]);
                op = parts[1];
                if (parts.Length >= 3)
                {
                    string st = parts[2];
                    ok = !(st.StartsWith("4") || st.StartsWith("5") || st.Contains("err", StringComparison.OrdinalIgnoreCase) || st.Contains("fail", StringComparison.OrdinalIgnoreCase) || st.Contains("deny", StringComparison.OrdinalIgnoreCase));
                }
                if (parts.Length >= 4 && !string.IsNullOrWhiteSpace(parts[3]))
                    source = parts[3];
            }
        }
        else
        {
            var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length >= 2)
            {
                time = ExtractTime(tokens[0].Trim('[', ']') + " " + (tokens.Length > 2 ? tokens[1].Trim('[', ']') : ""));
                op = tokens.FirstOrDefault(t => ToolMap.ContainsKey(t)) ?? tokens[Math.Min(2, tokens.Length - 1)];
                ok = !(line.Contains(" 40") || line.Contains(" 50") || line.Contains("ERR", StringComparison.OrdinalIgnoreCase) || line.Contains("fail", StringComparison.OrdinalIgnoreCase));
            }
        }

        if (string.IsNullOrWhiteSpace(op)) return null;
        string label = ToolMap.TryGetValue(op, out string? friendly) ? friendly : $"执行了 {op}";
        return new ActivityEntry(time, label, source, ok, Redact(line));
    }

    private static string ExtractTime(string text)
    {
        var m = System.Text.RegularExpressions.Regex.Match(text, @"\b(\d{2}:\d{2}:\d{2})\b");
        return m.Success ? m.Groups[1].Value : (text.Length > 8 ? text[..8] : text);
    }

    /// <summary>脱敏处理，确保界面或导出不会出现明文密钥。</summary>
    public static string Redact(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        text = System.Text.RegularExpressions.Regex.Replace(
            text, @"(?i)(Bearer\s+)[A-Za-z0-9\-._~+/=]{8,}", "$1***");
        text = System.Text.RegularExpressions.Regex.Replace(
            text, @"(?i)(""token""\s*:\s*"")[^""]{8,}("")", "$1***$2");
        return text;
    }

    public static List<string> ReadTailLines(string path, int maxLines)
    {
        try
        {
            if (!File.Exists(path)) return new List<string>();
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, System.Text.Encoding.UTF8, true);
            var q = new Queue<string>(maxLines + 1);
            string? line;
            while ((line = sr.ReadLine()) != null)
            {
                q.Enqueue(line);
                if (q.Count > maxLines) q.Dequeue();
            }
            return q.ToList();
        }
        catch
        {
            return new List<string>();
        }
    }
}
