using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using LinkDesk.Core;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LinkDesk.UI;

/// <summary>苹果风主页：总览状态卡 + 彩色图标 AI Bento 网格 + 内嵌分割线动态列表。</summary>
public sealed class HomePage : UserControl, ILinkDeskPage
{
    public string PageTitle => "主页";

    private readonly MainWindow _host;
    private readonly StackPanel _root = new() { Margin = new Thickness(0, 0, 18, 28) };

    public HomePage(MainWindow host)
    {
        _host = host;
        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _root
        };
    }

    public Task ActivateAsync()
    {
        Render();
        return Task.CompletedTask;
    }

    public void Render()
    {
        _root.Children.Clear();
        bool globalOn = AppConfigStore.Current.GlobalEnabled;
        bool engineOk = _host.EngineOnline;
        var snap = _host.ChannelSnapshot;
        var catalog = AiConnectorService.BuildCatalog(engineOk, snap);
        var pinnedIds = AppConfigStore.Current.EnabledConnectors;
        var featured = catalog
            .OrderByDescending(c => pinnedIds.Contains(c.Id))
            .ThenByDescending(c => c.Connected)
            .Take(4)
            .ToList();
        int connectedCount = catalog.Count(c => c.Connected);

        var btnCmd = UiFactory.ActionBtn("⌘K", SymbolRegular.Search24);
        btnCmd.ToolTip = "打开快捷指令面板 (Ctrl+K)";
        btnCmd.Click += (_, _) => _host.OpenCommandPalette();
        var btnShare = UiFactory.ActionBtn("分享媒体", SymbolRegular.Share24);
        btnShare.ToolTip = "选择或直接拖放图片/视频到窗口生成 15 分钟直链";
        btnShare.Click += (_, _) => _host.PromptShareLocalMedia();
        var btnAdd = UiFactory.ActionBtn("添加连接", SymbolRegular.Add24, ControlAppearance.Primary);
        btnAdd.Click += (_, _) => _host.Navigate(1);

        _root.Children.Add(UiFactory.PageHeader(
            "主页",
            $"{Environment.MachineName} · 已接入 {connectedCount} 个 AI · 拖放图片/视频可秒生直链",
            btnCmd, btnShare, btnAdd));

        // 1. Apple 系统设置风顶部主状态卡
        var hero = new Grid();
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        string glyphColor = !globalOn ? "SysOrangeBrush" : (engineOk ? "SysGreenBrush" : "SysGrayBrush");
        SymbolRegular sym = !globalOn ? SymbolRegular.PauseCircle24 : (engineOk ? SymbolRegular.ShieldCheckmark24 : SymbolRegular.PlugDisconnected24);
        hero.Children.Add(UiFactory.AppleGlyph(sym, glyphColor, 48, 12));

        var heroText = new StackPanel { Margin = new Thickness(16, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        var hTitle = new TextBlock
        {
            Text = !globalOn ? "已暂停全部 AI 连接" : (engineOk ? "一切就绪，安全运行中" : "正在等待本机引擎"),
            FontSize = 18.5,
            FontWeight = FontWeights.Bold
        };
        hTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        titleRow.Children.Add(hTitle);

        var policy = AccessPolicyStore.Load();
        string livePreset = AccessPolicyStore.DerivePreset(policy);
        bool approvalBlocking = policy.ApprovalEnabled && DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= policy.ApprovalAutoUntil;
        var badge = UiFactory.StatusBadge(
            PresetLabel(livePreset, approvalBlocking),
            approvalBlocking ? "WarnSoftBrush" : "AccentSoftBrush",
            approvalBlocking ? "WarnBrush" : "AccentBrush");
        badge.Margin = new Thickness(10, 0, 0, 0);
        badge.Cursor = System.Windows.Input.Cursors.Hand;
        badge.ToolTip = approvalBlocking
            ? "当前已开启命令审批（无弹窗，需在「动态与控制」中放行），点击前往设置"
            : "点击前往「设置」调整权限策略";
        badge.MouseLeftButtonUp += (_, _) => _host.Navigate(3);
        titleRow.Children.Add(badge);
        heroText.Children.Add(titleRow);

        string hDescText = !globalOn
            ? "当前不会响应任何外部 AI 的电脑操作请求，重新打开右侧开关即可恢复。"
            : (engineOk
                ? (snap.TailscaleOnline
                    ? $"永久域名已就绪（{snap.TailscaleDns}），手机与网页 AI 随时可连。"
                    : "本机 AI 工具已就绪；如需远程接入，请在「连接」中配置远程通道。")
                : "点击「修复连接」可自动检查并拉起本机引擎与代理服务。");
        var hDesc = UiFactory.MutedText(hDescText, 12.5);
        hDesc.Margin = new Thickness(0, 5, 0, 0);
        heroText.Children.Add(hDesc);
        Grid.SetColumn(heroText, 1);
        hero.Children.Add(heroText);

        var rightOps = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (!engineOk)
        {
            var btnRepair = UiFactory.ActionBtn("修复连接", SymbolRegular.Wrench24, ControlAppearance.Primary);
            btnRepair.Margin = new Thickness(0, 0, 12, 0);
            btnRepair.Click += async (_, _) =>
            {
                string msg = await RemoteTunnelService.RepairAllAsync();
                await _host.RefreshAllAsync();
                _host.ShowToast(msg);
            };
            rightOps.Children.Add(btnRepair);
        }

        var toggle = new ToggleSwitch
        {
            IsChecked = globalOn,
            OnContent = "已开启",
            OffContent = "已暂停"
        };
        toggle.Click += (_, _) =>
        {
            bool on = toggle.IsChecked == true;
            AppConfigStore.Current.GlobalEnabled = on;
            AppConfigStore.Save();
            try { PairStore.SetDesktopEnabled(on); } catch { }
            _host.ShowToast(on ? "已恢复 AI 连接" : "已暂停全部 AI 连接", isWarning: !on);
            Render();
        };
        rightOps.Children.Add(toggle);
        Grid.SetColumn(rightOps, 2);
        hero.Children.Add(rightOps);

        _root.Children.Add(UiFactory.Card(hero, padding: new Thickness(22, 20, 22, 20), margin: new Thickness(0, 0, 0, 24)));

        // 2. 常用 AI Bento 2x2 卡片网格
        var aiHead = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        aiHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        aiHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        aiHead.Children.Add(UiFactory.SectionTitle("常用 AI 连接"));
        var btnAllAi = UiFactory.ActionBtn("管理全部", null, ControlAppearance.Transparent, new Thickness(6, 2, 4, 2));
        btnAllAi.Click += (_, _) => _host.Navigate(1);
        Grid.SetColumn(btnAllAi, 1);
        aiHead.Children.Add(btnAllAi);
        _root.Children.Add(aiHead);

        var aiGrid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 24) };
        for (int i = 0; i < featured.Count; i++)
        {
            var card = BuildAiCard(featured[i]);
            card.Margin = new Thickness(i % 2 == 0 ? 0 : 7, 0, i % 2 == 0 ? 7 : 0, 14);
            aiGrid.Children.Add(card);
        }
        _root.Children.Add(aiGrid);

        // 3. 最近动态（macOS Grouped Inset List）
        var actHead = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        actHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        actHead.Children.Add(UiFactory.SectionTitle("最近动态"));
        var btnAllLog = UiFactory.ActionBtn("查看全部", null, ControlAppearance.Transparent, new Thickness(6, 2, 4, 2));
        btnAllLog.Click += (_, _) => _host.Navigate(2);
        Grid.SetColumn(btnAllLog, 1);
        actHead.Children.Add(btnAllLog);
        _root.Children.Add(actHead);

        var recent = ActivityFormatter.ReadRecent(5);
        if (recent.Count == 0)
        {
            _root.Children.Add(UiFactory.EmptyState(
                SymbolRegular.History24,
                "还没有操作记录",
                "等 Gemini、Muse 或其他 AI 助手协作时，动态会以清晰的人话实时显示。"));
        }
        else
        {
            var rows = recent.Select(entry =>
            {
                var row = new Grid { Margin = new Thickness(0, 11, 0, 11) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var time = new TextBlock
                {
                    Text = entry.Time,
                    FontFamily = new System.Windows.Media.FontFamily("SF Mono, Cascadia Mono, Consolas"),
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center
                };
                time.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                row.Children.Add(time);

                var msg = new TextBlock
                {
                    Text = entry.Title,
                    FontSize = 13.5,
                    FontWeight = FontWeights.Medium,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                };
                msg.SetResourceReference(TextBlock.ForegroundProperty, entry.Success ? "TextPrimaryBrush" : "DangerBrush");
                Grid.SetColumn(msg, 1);
                row.Children.Add(msg);

                var status = UiFactory.StatusBadge(
                    entry.Success ? "已完成" : "失败",
                    entry.Success ? "OkSoftBrush" : "DangerSoftBrush",
                    entry.Success ? "OkBrush" : "DangerBrush");
                Grid.SetColumn(status, 2);
                row.Children.Add(status);
                return (UIElement)row;
            });
            _root.Children.Add(UiFactory.GroupedList(rows, dividerIndent: 76));
        }
    }

    private Border BuildAiCard(AiConnectorItem item)
    {
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        top.Children.Add(UiFactory.AppleGlyph(
            UiFactory.ConnectorIcon(item.Id),
            item.Connected ? UiFactory.ConnectorColorKey(item.Id) : "SysGrayBrush",
            36, 9));

        var info = new StackPanel { Margin = new Thickness(13, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        var nm = new TextBlock { Text = item.Name, FontSize = 14, FontWeight = FontWeights.SemiBold };
        nm.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        var desc = UiFactory.MutedText(item.Tagline, 11.5);
        desc.TextTrimming = TextTrimming.CharacterEllipsis;
        info.Children.Add(nm);
        info.Children.Add(desc);
        Grid.SetColumn(info, 1);
        top.Children.Add(info);

        var pill = UiFactory.StatusBadge(
            item.StatusText,
            item.Connected ? "OkSoftBrush" : "SurfaceHoverBrush",
            item.Connected ? "OkBrush" : "TextMutedBrush");
        pill.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(pill, 2);
        top.Children.Add(pill);

        var chevron = new SymbolIcon
        {
            Symbol = SymbolRegular.ChevronRight24,
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0.55
        };
        chevron.SetResourceReference(Control.ForegroundProperty, "TextMutedBrush");
        Grid.SetColumn(chevron, 3);
        top.Children.Add(chevron);

        var card = UiFactory.Card(top, padding: new Thickness(16, 16, 14, 16));
        card.Cursor = System.Windows.Input.Cursors.Hand;
        card.MouseEnter += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "SurfaceHoverBrush");
        card.MouseLeave += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
        card.MouseLeftButtonUp += (_, _) =>
        {
            AppDialogs.ShowConnectorGuide(_host, item, () =>
            {
                _host.ShowToast($"已更新 {item.Name} 配置");
                Render();
            });
        };
        return card;
    }

    private static string PresetLabel(string preset, bool approvalBlocking) => preset switch
    {
        "readonly" => "仅只读",
        "full" => "完全访问",
        _ => approvalBlocking ? "需审批" : "均衡放行"
    };
}
