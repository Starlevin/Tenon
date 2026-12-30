using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LinkDesk.Core;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LinkDesk.UI;

/// <summary>Apple Spotlight 灵感 Ctrl+K 全局快捷命令面板（支持实时搜索与回车执行）。</summary>
public sealed class CommandPaletteWindow : Window
{
    public sealed record CommandEntry(string Title, string Subtitle, SymbolRegular Icon, string ColorKey, Action Run);

    private readonly MainWindow _host;
    private readonly List<CommandEntry> _all;
    private readonly System.Windows.Controls.TextBox _query = new();
    private readonly StackPanel _list = new();
    private List<CommandEntry> _filtered = new();

    public CommandPaletteWindow(MainWindow host)
    {
        _host = host;
        _all = BuildCommands();

        Title = "快捷指令";
        Width = 540;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Owner = host;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ShowInTaskbar = false;
        FontFamily = new System.Windows.Media.FontFamily("SF Pro Text, Segoe UI Variable Text, Microsoft YaHei UI");

        var shell = new StackPanel();
        var topRow = new Grid { Margin = new Thickness(14, 12, 14, 10) };
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var searchIcon = new SymbolIcon { Symbol = SymbolRegular.Search24, FontSize = 18, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        searchIcon.SetResourceReference(Control.ForegroundProperty, "TextMutedBrush");
        topRow.Children.Add(searchIcon);

        _query.FontSize = 15;
        _query.BorderThickness = new Thickness(0);
        _query.Background = System.Windows.Media.Brushes.Transparent;
        _query.VerticalAlignment = VerticalAlignment.Center;
        _query.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
        _query.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "AccentBrush");
        _query.TextChanged += (_, _) => FilterAndRender();
        Grid.SetColumn(_query, 1);
        topRow.Children.Add(_query);

        var escHint = UiFactory.StatusBadge("ESC", "SurfaceHoverBrush", "TextMutedBrush");
        Grid.SetColumn(escHint, 2);
        topRow.Children.Add(escHint);

        shell.Children.Add(topRow);
        var sep = new Border { Height = 1 };
        sep.SetResourceReference(Border.BackgroundProperty, "HairlineBrush");
        shell.Children.Add(sep);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 360,
            Padding = new Thickness(8),
            Content = _list
        };
        shell.Children.Add(scroll);

        var card = new Border
        {
            Child = shell,
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(12),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Colors.Black,
                BlurRadius = 28,
                ShadowDepth = 8,
                Direction = 270,
                Opacity = ThemeService.IsDark ? 0.55 : 0.16
            }
        };
        card.SetResourceReference(Border.BackgroundProperty, ThemeService.IsDark ? "SurfaceBrush" : "SurfaceBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderBrushStrong");
        Content = card;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
            else if (e.Key == Key.Enter && _filtered.Count > 0)
            {
                var cmd = _filtered[0];
                Close();
                cmd.Run();
            }
        };

        Loaded += (_, _) => { FilterAndRender(); _query.Focus(); };
        Deactivated += (_, _) => { try { Close(); } catch { } };
    }

    private List<CommandEntry> BuildCommands() => new()
    {
        new("分享本地图片或视频", "选择文件生成 15 分钟 HTTPS 播放直链并复制", SymbolRegular.Share24, "SysBlueBrush", () => _host.PromptShareLocalMedia()),
        new("复制 Gemini 永久 MCP 地址", "直接粘贴到 Gemini 关联应用", SymbolRegular.Copy24, "SysIndigoBrush", () =>
        {
            string url = _host.ChannelSnapshot.DetectedGeminiMcpUrl;
            if (string.IsNullOrWhiteSpace(url)) { _host.ShowToast("暂未检测到永久 MCP 地址", isWarning: true); return; }
            try { Clipboard.SetText(url); _host.ShowToast("已复制 Gemini 永久 MCP 地址"); } catch { }
        }),
        new("暂停 / 恢复全部 AI 连接", "立即切换全局总开关", SymbolRegular.PauseCircle24, "SysOrangeBrush", () => _host.ToggleGlobalEnabled()),
        new("切换浅色 / 深色主题", "立即在雾灰浅色与曜石深色之间切换", SymbolRegular.WeatherMoon24, "SysGrayBrush", () => ThemeService.Apply(ThemeService.IsDark ? "light" : "dark", _host)),
        new("切换材质：液态玻璃", "启用 HLSL GPU 折射与 DWM Acrylic", SymbolRegular.Sparkle24, "SysTealBrush", () => ThemeService.SetGlassMode("liquid", _host)),
        new("切换材质：云母", "静谧省电的 Windows 11 云母半透", SymbolRegular.Layer24, "SysGrayBrush", () => ThemeService.SetGlassMode("mica", _host)),
        new("切换材质：纯净实色", "高对比度零透明纯色界面", SymbolRegular.Square24, "SysGrayBrush", () => ThemeService.SetGlassMode("solid", _host)),
        new("环境自检与一键修复", "自动检查并拉起本机引擎与代理服务", SymbolRegular.Wrench24, "SysGreenBrush", () =>
        {
            _ = Task.Run(async () =>
            {
                string msg = await RemoteTunnelService.RepairAllAsync();
                await _host.RefreshAllAsync();
                _host.ShowToast(msg);
            });
        }),
        new("前往：主页", "查看总开关、常用 AI 与最近动态", SymbolRegular.Home24, "SysBlueBrush", () => _host.Navigate(0)),
        new("前往：连接", "管理 AI 客户端、远程通道与令牌", SymbolRegular.PlugConnected24, "SysGreenBrush", () => _host.Navigate(1)),
        new("前往：动态与控制", "查看操作轨迹、待审批与屏幕预览", SymbolRegular.History24, "SysOrangeBrush", () => _host.Navigate(2)),
        new("前往：设置", "安全策略、外观与 GitHub 自动更新", SymbolRegular.Settings24, "SysGrayBrush", () => _host.Navigate(3)),
        new("检查软件更新", "免限流 302 通道探测 GitHub 新 Release", SymbolRegular.ArrowSync24, "SysBlueBrush", () => { _host.Navigate(3); _ = _host.CheckUpdateSilentlyPublicAsync(); })
    };

    private void FilterAndRender()
    {
        string kw = _query.Text.Trim();
        _filtered = string.IsNullOrEmpty(kw)
            ? _all.ToList()
            : _all.Where(c => c.Title.Contains(kw, StringComparison.OrdinalIgnoreCase) || c.Subtitle.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();

        _list.Children.Clear();
        if (_filtered.Count == 0)
        {
            var empty = UiFactory.MutedText("未找到匹配的快捷指令", 13);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Margin = new Thickness(0, 20, 0, 20);
            _list.Children.Add(empty);
            return;
        }

        for (int i = 0; i < _filtered.Count; i++)
        {
            var cmd = _filtered[i];
            var row = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(UiFactory.AppleGlyph(cmd.Icon, cmd.ColorKey, 28, 7));

            var text = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var t = new TextBlock { Text = cmd.Title, FontSize = 13.5, FontWeight = FontWeights.Medium };
            t.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            var s = UiFactory.MutedText(cmd.Subtitle, 11.5);
            text.Children.Add(t);
            text.Children.Add(s);
            Grid.SetColumn(text, 1);
            row.Children.Add(text);

            var item = new Border
            {
                Child = row,
                Padding = new Thickness(10, 8, 10, 8),
                CornerRadius = new CornerRadius(9),
                Cursor = Cursors.Hand
            };
            int idx = i;
            if (idx == 0) item.SetResourceReference(Border.BackgroundProperty, "NavHoverBrush");
            else item.Background = System.Windows.Media.Brushes.Transparent;
            item.MouseEnter += (_, _) => item.SetResourceReference(Border.BackgroundProperty, "NavHoverBrush");
            item.MouseLeave += (_, _) => { if (idx != 0) item.Background = System.Windows.Media.Brushes.Transparent; };
            item.MouseLeftButtonUp += (_, _) => { Close(); cmd.Run(); };
            _list.Children.Add(item);
        }
    }
}
