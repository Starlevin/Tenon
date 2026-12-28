using System.Windows;
using System.Windows.Controls;
using LinkDesk.Core;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LinkDesk.UI;

/// <summary>连接中心：管理所有 AI 客户端接入、远程访问通道、独立令牌与多台电脑。</summary>
public sealed class ConnectionsPage : UserControl, ILinkDeskPage
{
    public string PageTitle => "连接";

    private readonly MainWindow _host;
    private readonly StackPanel _root = new() { Margin = new Thickness(0, 0, 16, 24) };
    private readonly Dictionary<string, bool> _deviceStatus = new();

    public ConnectionsPage(MainWindow host)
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
        var snap = _host.ChannelSnapshot;
        var catalog = AiConnectorService.BuildCatalog(_host.EngineOnline, snap);

        var btnRefresh = UiFactory.ActionBtn("重新检测", SymbolRegular.ArrowClockwise24);
        btnRefresh.Click += async (_, _) =>
        {
            await _host.RefreshAllAsync();
            _host.ShowToast("已重新检测本机 AI 客户端与远程通道");
        };
        _root.Children.Add(UiFactory.PageHeader(
            "连接",
            "自动探测已安装的 AI 软件，一键复制地址或写入本地配置",
            btnRefresh));

        // 1. 远程通道摘要卡
        var remote = new StackPanel();
        remote.Children.Add(UiFactory.SectionTitle("远程访问通道"));
        var rSub = UiFactory.MutedText("供手机端及 Gemini / Muse 等网页 AI 安全回连这台电脑。", 12);
        rSub.Margin = new Thickness(0, 3, 0, 12);
        remote.Children.Add(rSub);

        remote.Children.Add(ChannelRow(
            "Tailscale 永久域名",
            snap.TailscaleOnline ? $"在线 · {snap.TailscaleDns}" : snap.TailscaleStateText,
            snap.TailscaleOnline));
        remote.Children.Add(ChannelRow(
            "Gemini 永久 MCP 代理",
            snap.Proxy18791Online ? "运行中（独立系统托管）" : "未运行",
            snap.Proxy18791Online));
        remote.Children.Add(ChannelRow(
            "Muse 桥接通道",
            snap.Bridge18797Online || snap.Muse18790Online ? "运行中" : "未运行",
            snap.Bridge18797Online || snap.Muse18790Online));

        var rBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        if (!string.IsNullOrWhiteSpace(snap.DetectedGeminiMcpUrl))
        {
            var copyGemini = UiFactory.ActionBtn("复制 Gemini 永久地址", SymbolRegular.Copy24, ControlAppearance.Primary);
            copyGemini.Click += (_, _) =>
            {
                try { Clipboard.SetText(snap.DetectedGeminiMcpUrl); _host.ShowToast("已复制 Gemini 永久 MCP 地址"); } catch { }
            };
            rBtns.Children.Add(copyGemini);
        }
        if (snap.GeminiBridgeInstalled)
        {
            var btnGb = UiFactory.ActionBtn("打开 Gemini Bridge", SymbolRegular.Open24);
            btnGb.Margin = new Thickness(rBtns.Children.Count > 0 ? 8 : 0, 0, 0, 0);
            btnGb.Click += (_, _) =>
            {
                if (RemoteTunnelService.LaunchGeminiBridge()) _host.ShowToast("正在打开 Gemini Bridge");
                else _host.ShowToast("未找到 Gemini Bridge", isWarning: true);
            };
            rBtns.Children.Add(btnGb);
        }
        var btnSetUrl = UiFactory.ActionBtn("自定义远程地址", SymbolRegular.Link24);
        btnSetUrl.Margin = new Thickness(rBtns.Children.Count > 0 ? 8 : 0, 0, 0, 0);
        btnSetUrl.Click += (_, _) =>
        {
            string? val = AppDialogs.Input(_host, "自定义 Gemini 远程 MCP 地址", "留空表示自动探测本机 Tailscale 地址：", AppConfigStore.Current.CustomRemoteMcpUrl);
            if (val == null) return;
            AppConfigStore.Current.CustomRemoteMcpUrl = val.Trim();
            AppConfigStore.Save();
            _ = _host.RefreshAllAsync();
        };
        rBtns.Children.Add(btnSetUrl);
        remote.Children.Add(rBtns);

        _root.Children.Add(UiFactory.Card(remote, margin: new Thickness(0, 0, 0, 22)));

        // 2. AI 客户端库
        var catHead = UiFactory.SectionTitle("AI 客户端");
        catHead.Margin = new Thickness(0, 0, 0, 12);
        _root.Children.Add(catHead);

        var listStack = new StackPanel();
        for (int i = 0; i < catalog.Count; i++)
        {
            var item = catalog[i];
            var row = new Grid { Margin = new Thickness(0, 8, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.Children.Add(UiFactory.IconTile(
                UiFactory.ConnectorIcon(item.Id),
                item.Connected ? "AccentSoftBrush" : "SurfaceSubtleBrush",
                item.Connected ? "AccentBrush" : "TextMutedBrush",
                36));

            var info = new StackPanel { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            var nm = new TextBlock { Text = item.Name, FontSize = 13.5, FontWeight = FontWeights.SemiBold };
            nm.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            var desc = UiFactory.MutedText(item.Tagline, 12);
            info.Children.Add(nm);
            info.Children.Add(desc);
            Grid.SetColumn(info, 1);
            row.Children.Add(info);

            var badge = UiFactory.StatusBadge(
                item.StatusText,
                item.Connected ? "OkSoftBrush" : "SurfaceSubtleBrush",
                item.Connected ? "OkBrush" : "TextMutedBrush");
            badge.Margin = new Thickness(0, 0, 10, 0);
            Grid.SetColumn(badge, 2);
            row.Children.Add(badge);

            var btnCfg = UiFactory.ActionBtn(item.Connected ? "查看" : "配置");
            btnCfg.Click += (_, _) =>
            {
                AppDialogs.ShowConnectorGuide(_host, item, () =>
                {
                    _host.ShowToast($"已更新 {item.Name} 配置");
                    Render();
                });
            };
            Grid.SetColumn(btnCfg, 3);
            row.Children.Add(btnCfg);

            listStack.Children.Add(row);
            if (i < catalog.Count - 1)
            {
                var sep = new Border { Height = 1, Margin = new Thickness(0, 4, 0, 4) };
                sep.SetResourceReference(Border.BackgroundProperty, "BorderBrushSubtle");
                listStack.Children.Add(sep);
            }
        }
        _root.Children.Add(UiFactory.Card(listStack, padding: new Thickness(18, 10, 18, 10), margin: new Thickness(0, 0, 0, 22)));

        // 3. 独立令牌管理（可折叠保持干净）
        _root.Children.Add(BuildTokensExpander());

        // 4. 多台电脑
        _root.Children.Add(BuildDevicesExpander());
    }

    private FrameworkElement ChannelRow(string name, string detail, bool online)
    {
        var row = new Grid { Margin = new Thickness(0, 5, 0, 5) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel();
        var t = new TextBlock { Text = name, FontSize = 13, FontWeight = FontWeights.Medium };
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        var d = UiFactory.MutedText(detail, 11.5);
        left.Children.Add(t);
        left.Children.Add(d);
        row.Children.Add(left);

        var pill = UiFactory.StatusBadge(online ? "在线" : "未就绪", online ? "OkSoftBrush" : "SurfaceSubtleBrush", online ? "OkBrush" : "TextMutedBrush");
        Grid.SetColumn(pill, 1);
        row.Children.Add(pill);
        return row;
    }

    private FrameworkElement BuildTokensExpander()
    {
        var tokens = TokenStore.Load();
        var pair = PairStore.Read();
        var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };

        sp.Children.Add(UiFactory.MutedText($"主配对指纹：{PairStore.MaskFingerprint(pair.Hash)}（仅在本地保存哈希，不保存明文）", 12));
        var topBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 10) };
        var btnIssue = UiFactory.ActionBtn("签发新令牌", SymbolRegular.Add24, ControlAppearance.Primary);
        btnIssue.Click += (_, _) =>
        {
            string? name = AppDialogs.Input(_host, "签发独立访问令牌", "备注名称（例如：我的手机 / 笔记本）：", "设备-" + DateTime.Now.ToString("MMdd"));
            if (string.IsNullOrWhiteSpace(name)) return;
            string? scope = AppDialogs.Input(_host, "选择权限范围", "输入 readonly（只读）、workspace（文件）、full（全权限）：", "readonly");
            if (string.IsNullOrWhiteSpace(scope)) return;
            scope = scope.Trim().ToLowerInvariant() is "workspace" or "full" ? scope.Trim().ToLowerInvariant() : "readonly";

            string raw = TokenStore.GenerateRawToken();
            var list = TokenStore.Load();
            list.Insert(0, new AccessTokenRecord { Name = name.Trim(), Scope = scope, Hash = TokenStore.Sha256Hex(raw) });
            TokenStore.Save(list);
            AppDialogs.ShowSecret(_host, "令牌已创建", "请立即复制保存，关闭此窗口后将不再显示明文：", raw);
            Render();
        };
        var btnRotate = UiFactory.ActionBtn("轮换主令牌", SymbolRegular.ArrowClockwise24);
        btnRotate.Margin = new Thickness(8, 0, 0, 0);
        btnRotate.Click += (_, _) =>
        {
            if (!AppDialogs.Confirm(_host, "轮换主令牌", "轮换后旧令牌立即失效，所有使用旧令牌的客户端需重新填写。确定继续吗？", "确认轮换", danger: true))
                return;
            string raw = PairStore.RotatePrimaryToken();
            AppDialogs.ShowSecret(_host, "新主令牌", "请立即复制保存：", raw);
            Render();
        };
        topBtns.Children.Add(btnIssue);
        topBtns.Children.Add(btnRotate);
        sp.Children.Add(topBtns);

        foreach (var tk in tokens)
        {
            var r = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            r.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            r.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var t = new TextBlock { Text = $"{tk.Name} · {PairStore.MaskFingerprint(tk.Hash)}", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, tk.Revoked ? "TextMutedBrush" : "TextPrimaryBrush");
            r.Children.Add(t);

            var pill = UiFactory.StatusBadge(tk.Revoked ? "已吊销" : tk.Scope, tk.Revoked ? "DangerSoftBrush" : "AccentSoftBrush", tk.Revoked ? "DangerBrush" : "AccentBrush");
            pill.Margin = new Thickness(8, 0, 8, 0);
            Grid.SetColumn(pill, 1);
            r.Children.Add(pill);

            string id = tk.Id;
            bool revoked = tk.Revoked;
            var btn = UiFactory.ActionBtn(revoked ? "删除" : "吊销", null, revoked ? ControlAppearance.Secondary : ControlAppearance.Danger, new Thickness(10, 3, 10, 3));
            btn.Click += (_, _) =>
            {
                var list = TokenStore.Load();
                if (revoked) list.RemoveAll(x => x.Id == id);
                else { var hit = list.FirstOrDefault(x => x.Id == id); if (hit != null) hit.Revoked = true; }
                TokenStore.Save(list);
                _host.ShowToast(revoked ? "已移除记录" : "已吊销令牌");
                Render();
            };
            Grid.SetColumn(btn, 2);
            r.Children.Add(btn);
            sp.Children.Add(r);
        }

        return new Expander
        {
            Header = $"独立访问令牌（{tokens.Count(t => !t.Revoked)} 个有效）",
            IsExpanded = false,
            Margin = new Thickness(0, 0, 0, 14),
            Content = sp
        };
    }

    private FrameworkElement BuildDevicesExpander()
    {
        var devices = DeviceStore.Load();
        var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };

        var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        var btnProbe = UiFactory.ActionBtn("探测全部", SymbolRegular.Pulse24);
        btnProbe.Click += async (_, _) =>
        {
            foreach (var d in devices)
                _deviceStatus[d.Id] = await DeviceStore.ProbeAsync(d.Url);
            Render();
            _host.ShowToast("探测完成");
        };
        var btnAdd = UiFactory.ActionBtn("添加电脑", SymbolRegular.Add24, ControlAppearance.Primary);
        btnAdd.Margin = new Thickness(8, 0, 0, 0);
        btnAdd.Click += (_, _) =>
        {
            string? nm = AppDialogs.Input(_host, "添加电脑（1/2）", "设备名称：", "家里台式机");
            if (string.IsNullOrWhiteSpace(nm)) return;
            string? url = AppDialogs.Input(_host, "添加电脑（2/2）", "服务地址：", "http://100.x.x.x:18797");
            if (string.IsNullOrWhiteSpace(url)) return;
            devices.Add(new DeviceRecord { Name = nm.Trim(), Url = url.Trim() });
            DeviceStore.Save(devices);
            Render();
        };
        btns.Children.Add(btnProbe);
        btns.Children.Add(btnAdd);
        sp.Children.Add(btns);

        foreach (var d in devices)
        {
            var r = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            r.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = new TextBlock { Text = $"{d.Name} · {d.Url}", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            r.Children.Add(t);
            bool probed = _deviceStatus.TryGetValue(d.Id, out bool online);
            var pill = UiFactory.StatusBadge(probed ? (online ? "在线" : "离线") : "未检测",
                probed ? (online ? "OkSoftBrush" : "DangerSoftBrush") : "SurfaceSubtleBrush",
                probed ? (online ? "OkBrush" : "DangerBrush") : "TextMutedBrush");
            Grid.SetColumn(pill, 1);
            r.Children.Add(pill);
            sp.Children.Add(r);
        }

        return new Expander
        {
            Header = $"我的电脑（{devices.Count} 台）",
            IsExpanded = false,
            Margin = new Thickness(0, 0, 0, 14),
            Content = sp
        };
    }
}
