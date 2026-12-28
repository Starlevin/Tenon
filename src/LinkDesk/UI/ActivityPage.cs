using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using LinkDesk.Core;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace LinkDesk.UI;

/// <summary>动态与控制：实时动态 | 待审批 | 远程看屏，底层窗口/进程/命令全部折叠到按需高级工具。</summary>
public sealed class ActivityPage : UserControl, ILinkDeskPage
{
    public string PageTitle => "动态与控制";

    private readonly MainWindow _host;
    private readonly LocalEngineClient _engine = new();
    private readonly StackPanel _content = new();
    private int _tab; // 0=动态 1=审批 2=控屏

    public ActivityPage(MainWindow host)
    {
        _host = host;
        var root = new StackPanel { Margin = new Thickness(0, 0, 16, 24) };

        var btnRefresh = UiFactory.ActionBtn("刷新", SymbolRegular.ArrowClockwise24);
        btnRefresh.Click += (_, _) => Render();
        root.Children.Add(UiFactory.PageHeader("动态与控制", "查看 AI 做过什么、处理待确认请求，或按需查看当前屏幕", btnRefresh));

        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
        string[] labels = { "操作动态", "待审批", "屏幕预览" };
        for (int i = 0; i < labels.Length; i++)
        {
            int idx = i;
            var b = UiFactory.ActionBtn(labels[i], null, ControlAppearance.Secondary);
            b.Tag = idx;
            b.Margin = new Thickness(0, 0, 8, 0);
            b.Click += (_, _) => { _tab = idx; RenderTabBar(tabs); RenderBody(); };
            tabs.Children.Add(b);
        }
        RenderTabBar(tabs);
        root.Children.Add(tabs);
        root.Children.Add(_content);

        // 高级运维工具（折叠收起，保持主界面清爽但能力 100% 保留）
        var advExpander = new Expander
        {
            Header = "高级本机工具（打开的窗口 / 正在运行程序 / 临时命令）",
            IsExpanded = false,
            Margin = new Thickness(0, 22, 0, 0),
            Content = BuildAdvancedTools()
        };
        root.Children.Add(advExpander);

        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = root
        };
    }

    public Task ActivateAsync()
    {
        Render();
        return Task.CompletedTask;
    }

    public void Render()
    {
        RenderBody();
    }

    private void RenderTabBar(StackPanel tabs)
    {
        int pendingCount = ApprovalStore.Load().Count(x => x.Status == "pending");
        for (int i = 0; i < tabs.Children.Count; i++)
        {
            if (tabs.Children[i] is not Wpf.Ui.Controls.Button b) continue;
            b.Appearance = i == _tab ? ControlAppearance.Primary : ControlAppearance.Secondary;
            if (i == 1)
                b.Content = pendingCount > 0 ? $"待审批（{pendingCount}）" : "待审批";
        }
    }

    private void RenderBody()
    {
        _content.Children.Clear();
        if (_tab == 0) RenderLogs();
        else if (_tab == 1) RenderApprovals();
        else RenderScreen();
    }

    private void RenderLogs()
    {
        var items = ActivityFormatter.ReadRecent(60);
        if (items.Count == 0)
        {
            _content.Children.Add(UiFactory.EmptyState(SymbolRegular.History24, "暂无动态记录", "当已连接的 AI 读取文件、截屏或运行命令时，记录会出现在这里。"));
            return;
        }
        var sp = new StackPanel();
        for (int i = 0; i < items.Count; i++)
        {
            var e = items[i];
            var row = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var tm = new TextBlock { Text = e.Time, FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            tm.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            row.Children.Add(tm);

            var title = new TextBlock { Text = $"{e.Title}  ·  {e.Source}", FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            title.SetResourceReference(TextBlock.ForegroundProperty, e.Success ? "TextPrimaryBrush" : "DangerBrush");
            Grid.SetColumn(title, 1);
            row.Children.Add(title);

            var badge = UiFactory.StatusBadge(e.Success ? "完成" : "失败", e.Success ? "OkSoftBrush" : "DangerSoftBrush", e.Success ? "OkBrush" : "DangerBrush");
            Grid.SetColumn(badge, 2);
            row.Children.Add(badge);

            sp.Children.Add(row);
            if (i < items.Count - 1)
            {
                var sep = new Border { Height = 1, Margin = new Thickness(0, 3, 0, 3) };
                sep.SetResourceReference(Border.BackgroundProperty, "BorderBrushSubtle");
                sp.Children.Add(sep);
            }
        }
        _content.Children.Add(UiFactory.Card(sp, padding: new Thickness(18, 10, 18, 10)));
    }

    private void RenderApprovals()
    {
        var pending = ApprovalStore.Load().Where(x => x.Status == "pending").ToList();
        if (pending.Count == 0)
        {
            _content.Children.Add(UiFactory.EmptyState(SymbolRegular.ShieldCheckmark24, "目前没有待确认的操作", "当 AI 请求执行高危操作（如运行命令、关闭程序）时，确认卡片会显示在这里。"));
            return;
        }

        var list = new StackPanel();
        foreach (var it in pending)
        {
            var inner = new Grid();
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            var head = new TextBlock { Text = $"{it.Tool}（来自 {it.TokenLabel}）", FontSize = 14, FontWeight = FontWeights.SemiBold };
            head.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            var desc = UiFactory.MutedText(it.Summary, 12.5);
            desc.Margin = new Thickness(0, 4, 0, 0);
            left.Children.Add(head);
            left.Children.Add(desc);
            inner.Children.Add(left);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string id = it.Id;
            var ok = UiFactory.ActionBtn("允许", SymbolRegular.Checkmark24, ControlAppearance.Primary);
            ok.Click += (_, _) => { ApprovalStore.Decide(id, "approved"); _host.ShowToast("已允许执行"); Render(); };
            var no = UiFactory.ActionBtn("拒绝", SymbolRegular.Dismiss24, ControlAppearance.Danger);
            no.Margin = new Thickness(8, 0, 0, 0);
            no.Click += (_, _) => { ApprovalStore.Decide(id, "denied"); _host.ShowToast("已拒绝操作"); Render(); };
            btns.Children.Add(ok);
            btns.Children.Add(no);
            Grid.SetColumn(btns, 1);
            inner.Children.Add(btns);

            list.Children.Add(UiFactory.Card(inner, margin: new Thickness(0, 0, 0, 10)));
        }
        _content.Children.Add(list);
    }

    private void RenderScreen()
    {
        var sp = new StackPanel();
        var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        var preview = new System.Windows.Controls.Image { MaxHeight = 420, Stretch = System.Windows.Media.Stretch.Uniform };
        var status = UiFactory.MutedText("点击「捕获当前屏幕」预览主显示器画面（不会干扰鼠标键盘）。", 12.5);
        status.VerticalAlignment = VerticalAlignment.Center;
        status.Margin = new Thickness(12, 0, 0, 0);

        var btnCap = UiFactory.ActionBtn("捕获当前屏幕", SymbolRegular.Camera24, ControlAppearance.Primary);
        btnCap.Click += async (_, _) =>
        {
            btnCap.IsEnabled = false;
            status.Text = "正在截图…";
            try
            {
                byte[]? bytes = await _engine.ScreenshotBytesAsync(1440);
                if (bytes != null && bytes.Length > 0)
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = new MemoryStream(bytes);
                    bmp.EndInit();
                    bmp.Freeze();
                    preview.Source = bmp;
                    status.Text = $"已更新 · {DateTime.Now:HH:mm:ss}";
                }
                else
                {
                    status.Text = "未返回画面数据";
                }
            }
            catch (Exception ex)
            {
                status.Text = "截图失败：" + ex.Message;
            }
            finally
            {
                btnCap.IsEnabled = true;
            }
        };

        top.Children.Add(btnCap);
        top.Children.Add(status);
        sp.Children.Add(top);
        sp.Children.Add(UiFactory.Card(preview, padding: new Thickness(10), subtle: true));
        _content.Children.Add(UiFactory.Card(sp));
    }

    private FrameworkElement BuildAdvancedTools()
    {
        var sp = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var output = new System.Windows.Controls.TextBox
        {
            IsReadOnly = true,
            MinHeight = 140,
            MaxHeight = 260,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"),
            FontSize = 11.5,
            Padding = new Thickness(10),
            Text = "按需点击上方按钮查看实时结果。",
            Margin = new Thickness(0, 10, 0, 0)
        };
        output.SetResourceReference(Control.BackgroundProperty, "SurfaceSubtleBrush");
        output.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
        output.SetResourceReference(Control.BorderBrushProperty, "BorderBrushSubtle");

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        var bWin = UiFactory.ActionBtn("列出打开窗口", SymbolRegular.Window24);
        bWin.Click += async (_, _) =>
        {
            try
            {
                var r = await _engine.CallToolAsync("list_windows");
                output.Text = LocalEngineClient.TextFromContent(r);
            }
            catch (Exception ex) { output.Text = "读取失败：" + ex.Message; }
        };
        var bProc = UiFactory.ActionBtn("查看运行进程", SymbolRegular.Apps24);
        bProc.Margin = new Thickness(8, 0, 0, 0);
        bProc.Click += async (_, _) =>
        {
            try
            {
                var r = await _engine.CallToolAsync("list_processes");
                output.Text = LocalEngineClient.TextFromContent(r);
            }
            catch (Exception ex) { output.Text = "读取失败：" + ex.Message; }
        };
        btnRow.Children.Add(bWin);
        btnRow.Children.Add(bProc);
        sp.Children.Add(btnRow);

        var cmdRow = new Grid();
        cmdRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cmdRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var cmdBox = new TextBox { PlaceholderText = "可选：输入一次性 PowerShell 命令（例如 Get-Date）" };
        cmdRow.Children.Add(cmdBox);
        var bRun = UiFactory.ActionBtn("运行", SymbolRegular.Play24, ControlAppearance.Primary);
        bRun.Margin = new Thickness(8, 0, 0, 0);
        bRun.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(cmdBox.Text)) return;
            try
            {
                var r = await _engine.CallToolAsync("run_command", new JsonObject { ["command"] = cmdBox.Text.Trim() });
                output.Text = LocalEngineClient.TextFromContent(r);
            }
            catch (Exception ex) { output.Text = "执行失败：" + ex.Message; }
        };
        Grid.SetColumn(bRun, 1);
        cmdRow.Children.Add(bRun);
        sp.Children.Add(cmdRow);
        sp.Children.Add(output);
        return UiFactory.Card(sp, padding: new Thickness(16));
    }
}
