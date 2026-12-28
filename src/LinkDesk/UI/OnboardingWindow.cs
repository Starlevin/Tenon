using System.Windows;
using System.Windows.Controls;
using LinkDesk.Core;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LinkDesk.UI;

/// <summary>首次运行 3 步引导向导：环境自检 → 安全预设 → 选择要接入的 AI。</summary>
public sealed class OnboardingWindow : Window
{
    private readonly StackPanel _body = new();
    private readonly TextBlock _stepLabel = new();
    private int _step;
    private string _selectedPreset = "balanced";
    private readonly HashSet<string> _selectedAis = new() { "gemini", "muse", "antigravity" };

    public OnboardingWindow(Window? owner = null)
    {
        Title = "欢迎使用 Tenon";
        Width = 580;
        Height = 470;
        WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        if (owner != null) Owner = owner;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI");
        SetResourceReference(Control.BackgroundProperty, "CanvasBrush");

        var root = new Grid { Margin = new Thickness(32, 26, 32, 24) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _stepLabel.FontSize = 12;
        _stepLabel.FontWeight = FontWeights.Medium;
        _stepLabel.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        _stepLabel.Margin = new Thickness(0, 0, 0, 10);
        root.Children.Add(_stepLabel);

        Grid.SetRow(_body, 1);
        root.Children.Add(_body);

        var footer = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var btnSkip = UiFactory.ActionBtn("跳过", null, ControlAppearance.Transparent);
        btnSkip.Click += (_, _) => Finish(applyPreset: false);
        footer.Children.Add(btnSkip);

        var navBtns = new StackPanel { Orientation = Orientation.Horizontal };
        var btnPrev = UiFactory.ActionBtn("上一步");
        btnPrev.Click += (_, _) => { if (_step > 0) { _step--; RenderStep(); } };
        var btnNext = UiFactory.ActionBtn("下一步", null, ControlAppearance.Primary);
        btnNext.Margin = new Thickness(8, 0, 0, 0);
        btnNext.Click += (_, _) =>
        {
            if (_step < 2) { _step++; RenderStep(); }
            else Finish(applyPreset: true);
        };
        navBtns.Children.Add(btnPrev);
        navBtns.Children.Add(btnNext);
        Grid.SetColumn(navBtns, 1);
        footer.Children.Add(navBtns);

        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        Content = root;
        RenderStep();
    }

    private void RenderStep()
    {
        _body.Children.Clear();
        _stepLabel.Text = $"快速设置  ·  第 {_step + 1} / 3 步";

        if (_step == 0)
        {
            _body.Children.Add(UiFactory.PageTitle("把你常用的 AI 连到这台电脑"));
            _body.Children.Add(UiFactory.PageSubtitle("Tenon 会在本机为你建立安全、统一、随时可暂停的连接通道，不收集任何个人数据。"));

            var list = new StackPanel { Margin = new Thickness(0, 20, 0, 0) };
            bool engineCfg = LocalEngineClient.IsConfigured();
            bool hasLegacy = AppPaths.HasLegacyInstallation();
            list.Children.Add(CheckRow("独立配置目录", AppPaths.DataDir, true));
            list.Children.Add(CheckRow("本机桌面操作引擎 (ok-use)", engineCfg ? "已检测到，可直接联动" : "稍后可在设置中安装或接入", engineCfg));
            list.Children.Add(CheckRow("历史数据兼容", hasLegacy ? "检测到旧版 ok-use Muse，将自动兼容读取" : "全新独立环境", true));
            _body.Children.Add(UiFactory.Card(list, padding: new Thickness(16, 12, 16, 12)));
        }
        else if (_step == 1)
        {
            _body.Children.Add(UiFactory.PageTitle("选择默认安全策略"));
            _body.Children.Add(UiFactory.PageSubtitle("你随时可以在主页总开关一键暂停，或在设置中单独调整。"));

            var options = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
            options.Children.Add(PresetCard("readonly", "谨慎模式（只读）", "仅允许查看文件与屏幕信息，禁止运行命令与后台操控。"));
            options.Children.Add(PresetCard("balanced", "均衡模式（推荐）", "允许日常协作，涉及运行命令或高危操作时先等你确认。"));
            options.Children.Add(PresetCard("full", "完全放开", "信任当前连接，直接执行文件与桌面操作（请仅在私人环境使用）。"));
            _body.Children.Add(options);
        }
        else
        {
            _body.Children.Add(UiFactory.PageTitle("你想先连接哪些 AI？"));
            _body.Children.Add(UiFactory.PageSubtitle("勾选的项目会优先置顶显示在主页，方便你一键复制地址或写入配置。"));

            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 18, 0, 0) };
            foreach (var (id, label, desc) in new[]
            {
                ("gemini", "Gemini 网页/桌面", "永久 HTTPS 连接"),
                ("muse", "Muse", "手机与网页控制"),
                ("antigravity", "Antigravity", "本机 IDE 直连"),
                ("claude", "Claude Desktop", "本地配置一键写入"),
                ("codex", "OpenAI Codex", "CLI 与桌面配置"),
                ("cursor", "Cursor", "编辑器内联调用")
            })
            {
                var cb = new CheckBox
                {
                    IsChecked = _selectedAis.Contains(id),
                    Content = $"{label}  ·  {desc}",
                    FontSize = 12.5,
                    Margin = new Thickness(0, 2, 0, 2)
                };
                string key = id;
                cb.Checked += (_, _) => _selectedAis.Add(key);
                cb.Unchecked += (_, _) => _selectedAis.Remove(key);
                grid.Children.Add(UiFactory.Card(cb, padding: new Thickness(14, 12, 14, 12), margin: new Thickness(0, 0, 10, 10), subtle: true));
            }
            _body.Children.Add(grid);
        }
    }

    private FrameworkElement CheckRow(string title, string detail, bool ok)
    {
        var row = new Grid { Margin = new Thickness(0, 7, 0, 7) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel();
        var t = new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.Medium };
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        var d = UiFactory.MutedText(detail, 11.5);
        left.Children.Add(t);
        left.Children.Add(d);
        row.Children.Add(left);

        var badge = UiFactory.StatusBadge(ok ? "就绪" : "可选", ok ? "OkSoftBrush" : "WarnSoftBrush", ok ? "OkBrush" : "WarnBrush");
        Grid.SetColumn(badge, 1);
        row.Children.Add(badge);
        return row;
    }

    private Border PresetCard(string id, string title, string desc)
    {
        bool active = _selectedPreset == id;
        var sp = new StackPanel();
        var t = new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold };
        t.SetResourceReference(TextBlock.ForegroundProperty, active ? "AccentBrush" : "TextPrimaryBrush");
        var d = UiFactory.MutedText(desc, 12);
        d.Margin = new Thickness(0, 3, 0, 0);
        sp.Children.Add(t);
        sp.Children.Add(d);

        var card = UiFactory.Card(sp, padding: new Thickness(16, 12, 16, 12), margin: new Thickness(0, 0, 0, 10));
        card.Cursor = System.Windows.Input.Cursors.Hand;
        if (active)
        {
            card.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            card.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
        }
        card.MouseLeftButtonUp += (_, _) =>
        {
            _selectedPreset = id;
            RenderStep();
        };
        return card;
    }

    private void Finish(bool applyPreset)
    {
        // 保护既有连接策略：若本机已有 access-policy.json 且用户跳过引导，则绝不覆盖
        if (applyPreset || !File.Exists(AccessPolicyStore.ActivePath))
            AccessPolicyStore.ApplyPreset(_selectedPreset);
        if (_selectedAis.Count > 0)
            AppConfigStore.Current.EnabledConnectors = _selectedAis.ToList();
        AppConfigStore.Current.OnboardingCompleted = true;
        AppConfigStore.Save();
        DialogResult = true;
        Close();
    }
}
