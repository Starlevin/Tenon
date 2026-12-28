using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using LinkDesk.Core;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LinkDesk.UI;

/// <summary>主页：一眼看清连接状态、总开关、已接入的 AI 与最近 5 条人话动态。</summary>
public sealed class HomePage : UserControl, ILinkDeskPage
{
    public string PageTitle => "主页";

    private readonly MainWindow _host;
    private readonly StackPanel _root = new() { Margin = new Thickness(0, 0, 16, 24) };

    public HomePage(MainWindow host)
    {
        _host = host;
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _root
        };
        Content = scroll;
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

        var btnRefresh = UiFactory.ActionBtn("刷新", SymbolRegular.ArrowClockwise24);
        btnRefresh.Click += async (_, _) =>
        {
            await _host.RefreshAllAsync();
            _host.ShowToast("状态已刷新");
        };
        var btnAdd = UiFactory.ActionBtn("添加连接", SymbolRegular.Add24, ControlAppearance.Primary);
        btnAdd.Click += (_, _) => _host.Navigate(1);

        _root.Children.Add(UiFactory.PageHeader(
            "主页",
            $"{Environment.MachineName} · 已连接 {connectedCount} 个 AI 客户端",
            btnRefresh, btnAdd));

        // 1. 核心状态与总开关卡
        var hero = new Grid();
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        string iconBg = !globalOn ? "WarnSoftBrush" : (engineOk ? "OkSoftBrush" : "DangerSoftBrush");
        string iconFg = !globalOn ? "WarnBrush" : (engineOk ? "OkBrush" : "DangerBrush");
        SymbolRegular sym = !globalOn ? SymbolRegular.PauseCircle24 : (engineOk ? SymbolRegular.ShieldCheckmark24 : SymbolRegular.PlugDisconnected24);
        hero.Children.Add(UiFactory.IconTile(sym, iconBg, iconFg, 48));

        var heroText = new StackPanel { Margin = new Thickness(16, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        var hTitle = new TextBlock
        {
            Text = !globalOn ? "已暂停所有 AI 连接" : (engineOk ? "一切就绪，安全运行中" : "正在等待本机引擎启动"),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold
        };
        hTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        titleRow.Children.Add(hTitle);

        var badge = UiFactory.StatusBadge(
            PresetLabel(AppConfigStore.Current.SecurityPreset),
            "AccentSoftBrush", "AccentBrush");
        badge.Margin = new Thickness(10, 0, 0, 0);
        titleRow.Children.Add(badge);
        heroText.Children.Add(titleRow);

        string hDescText = !globalOn
            ? "当前不会响应任何外部 AI 的电脑操作请求，重新打开总开关即可恢复。"
            : (engineOk
                ? (snap.TailscaleOnline
                    ? $"永久远程域名已就绪（{snap.TailscaleDns}），手机与网页 AI 可随时安全连接。"
                    : "本机 AI 工具已就绪；如需手机或网页 AI 远程连接，请前往「连接」开启远程通道。")
                : "点击「修复连接」可自动检查并拉起本机引擎与后台代理。");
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
            OnContent = "允许连接",
            OffContent = "已暂停"
        };
        toggle.Click += (_, _) =>
        {
            bool on = toggle.IsChecked == true;
            AppConfigStore.Current.GlobalEnabled = on;
            AppConfigStore.Save();
            try { PairStore.SetDesktopEnabled(on); } catch { }
            _host.ShowToast(on ? "已恢复 AI 连接" : "已暂停所有 AI 连接", isWarning: !on);
            Render();
        };
        rightOps.Children.Add(toggle);
        Grid.SetColumn(rightOps, 2);
        hero.Children.Add(rightOps);

        _root.Children.Add(UiFactory.Card(hero, padding: new Thickness(22, 20, 22, 20), margin: new Thickness(0, 0, 0, 22)));

        // 2. 已接入的 AI（2x2 简洁卡片网格）
        var aiHead = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        aiHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        aiHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        aiHead.Children.Add(UiFactory.SectionTitle("常用 AI 连接"));
        var btnAllAi = UiFactory.ActionBtn("管理全部", null, ControlAppearance.Transparent, new Thickness(6, 2, 6, 2));
        btnAllAi.Click += (_, _) => _host.Navigate(1);
        Grid.SetColumn(btnAllAi, 1);
        aiHead.Children.Add(btnAllAi);
        _root.Children.Add(aiHead);

        var aiGrid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 22) };
        for (int i = 0; i < featured.Count; i++)
        {
            var item = featured[i];
            var card = BuildAiCard(item);
            card.Margin = new Thickness(i % 2 == 0 ? 0 : 6, 0, i % 2 == 0 ? 6 : 0, 12);
            aiGrid.Children.Add(card);
        }
        _root.Children.Add(aiGrid);

        // 3. 最近动态（仅 5 条人话摘要）
        var actHead = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        actHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        actHead.Children.Add(UiFactory.SectionTitle("最近动态"));
        var btnAllLog = UiFactory.ActionBtn("查看全部", null, ControlAppearance.Transparent, new Thickness(6, 2, 6, 2));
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
                "等 Gemini、Muse 或其他 AI 助手通过这里协作时，动态会以清晰的人话实时显示。"));
        }
        else
        {
            var list = new StackPanel();
            for (int i = 0; i < recent.Count; i++)
            {
                var entry = recent[i];
                var row = new Grid { Margin = new Thickness(0, 6, 0, 6) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var time = new TextBlock
                {
                    Text = entry.Time,
                    FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"),
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center
                };
                time.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                row.Children.Add(time);

                var msg = new TextBlock
                {
                    Text = $"{entry.Title}",
                    FontSize = 13,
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

                list.Children.Add(row);
                if (i < recent.Count - 1)
                {
                    var sep = new Border { Height = 1, Margin = new Thickness(0, 4, 0, 4) };
                    sep.SetResourceReference(Border.BackgroundProperty, "BorderBrushSubtle");
                    list.Children.Add(sep);
                }
            }
            _root.Children.Add(UiFactory.Card(list, padding: new Thickness(18, 10, 18, 10)));
        }
    }

    private Border BuildAiCard(AiConnectorItem item)
    {
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        top.Children.Add(UiFactory.IconTile(
            UiFactory.ConnectorIcon(item.Id),
            item.Connected ? "AccentSoftBrush" : "SurfaceSubtleBrush",
            item.Connected ? "AccentBrush" : "TextMutedBrush",
            36));

        var info = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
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
            item.Connected ? "OkSoftBrush" : "SurfaceSubtleBrush",
            item.Connected ? "OkBrush" : "TextMutedBrush");
        Grid.SetColumn(pill, 2);
        top.Children.Add(pill);

        var card = UiFactory.Card(top, padding: new Thickness(16, 15, 16, 15));
        card.Cursor = System.Windows.Input.Cursors.Hand;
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

    private static string PresetLabel(string preset) => preset switch
    {
        "readonly" => "仅只读",
        "full" => "完全访问",
        _ => "均衡审批"
    };
}
