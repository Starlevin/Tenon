using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using LinkDesk.Core;
using Microsoft.Win32;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LinkDesk.UI;

/// <summary>苹果风系统设置页：Grouped Inset Lists + Segmented Controls，秩序井然。</summary>
public sealed class SettingsPage : UserControl, ILinkDeskPage
{
    public string PageTitle => "设置";

    private readonly MainWindow _host;
    private readonly StackPanel _root = new() { Margin = new Thickness(0, 0, 18, 28) };
    private string _updateStatus = "";
    private UpdateInfo? _latestUpdate;
    private bool _updating;

    public SettingsPage(MainWindow host)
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
        var cfg = AppConfigStore.Current;
        var policy = AccessPolicyStore.Load();

        _root.Children.Add(UiFactory.PageHeader("设置", "安全策略、外观偏好、软件更新与环境体检"));

        // 1. 安全与权限（macOS 分组）
        AddSectionHeader("安全与权限");
        string livePreset = AccessPolicyStore.DerivePreset(policy);
        var presetCtrl = UiFactory.SegmentedControl(
            new[] { ("readonly", "仅只读"), ("balanced", "均衡审批"), ("full", "完全放开") },
            livePreset,
            id =>
            {
                AccessPolicyStore.ApplyPreset(id);
                _host.ShowToast("已更新安全预设");
                Render();
            });

        var swApprove = new ToggleSwitch { IsChecked = policy.ApprovalEnabled, OnContent = "开启", OffContent = "关闭" };
        swApprove.Click += (_, _) =>
        {
            policy.ApprovalEnabled = swApprove.IsChecked == true;
            AccessPolicyStore.Save(policy);
            _host.ShowToast(policy.ApprovalEnabled ? "已开启命令审批（无弹窗，请在「动态与控制」放行）" : "已关闭操作前确认");
            Render();
        };

        var secRows = new List<UIElement>
        {
            UiFactory.SettingRow("默认权限预设", "一键切换所有已连接 AI 的操作边界，始终与实际生效策略保持一致。", presetCtrl),
            UiFactory.SettingRow("高危操作审批", "开启后运行命令、结束进程或启动软件会进入「动态与控制」等待手动放行（无弹窗，120 秒未确认则拒绝）。", swApprove),
            BuildFolderRow(policy)
        };
        _root.Children.Add(UiFactory.GroupedList(secRows, margin: new Thickness(0, 0, 0, 22)));

        // 2. 外观与通用
        AddSectionHeader("外观与通用");
        var themeCtrl = UiFactory.SegmentedControl(
            new[] { ("light", "浅色"), ("dark", "深色") },
            ThemeService.IsDark ? "dark" : "light",
            id => { ThemeService.Apply(id, _host); Render(); });

        var glassCtrl = UiFactory.SegmentedControl(
            new[] { ("liquid", "液态玻璃"), ("mica", "云母"), ("solid", "纯净实色") },
            ThemeService.CurrentGlassMode,
            id => { ThemeService.SetGlassMode(id, _host); Render(); });

        var swAutoStart = new ToggleSwitch { IsChecked = RemoteTunnelService.IsAutoStartEnabled(), OnContent = "开启", OffContent = "关闭" };
        swAutoStart.Click += (_, _) =>
        {
            try
            {
                RemoteTunnelService.SetAutoStart(swAutoStart.IsChecked == true);
                _host.ShowToast(swAutoStart.IsChecked == true ? "已开启开机自启" : "已关闭开机自启");
            }
            catch (Exception ex) { _host.ShowToast("设置失败：" + ex.Message, isError: true); }
        };

        var swTray = new ToggleSwitch { IsChecked = cfg.MinimizeToTray, OnContent = "开启", OffContent = "关闭" };
        swTray.Click += (_, _) =>
        {
            cfg.MinimizeToTray = swTray.IsChecked == true;
            AppConfigStore.Save();
        };

        _root.Children.Add(UiFactory.GroupedList(new UIElement[]
        {
            UiFactory.SettingRow("外观", "经典雾灰浅色与曜石深色，随时切换。", themeCtrl),
            UiFactory.SettingRow("材质", "真实 Windows DWM 液态玻璃折射、云母半透或纯净实色。", glassCtrl),
            UiFactory.SettingRow("开机自动启动", "登录 Windows 后静默驻留托盘，确保 AI 随时可连。", swAutoStart),
            UiFactory.SettingRow("关闭时最小化到托盘", "防止误点关闭导致连接中断。", swTray)
        }, margin: new Thickness(0, 0, 0, 22)));

        // 3. 软件更新（GitHub Releases）
        AddSectionHeader("软件更新");
        string lastStr = string.IsNullOrWhiteSpace(cfg.LastUpdateCheck) ? "尚未检查" : $"上次检查：{cfg.LastUpdateCheck}";
        string statusLine = string.IsNullOrWhiteSpace(_updateStatus)
            ? $"当前版本 v{UpdateService.GetCurrentVersion()} · {lastStr}"
            : _updateStatus;

        var updBtns = new StackPanel { Orientation = Orientation.Horizontal };
        var btnCheck = UiFactory.ActionBtn(_updating ? "处理中…" : "检查更新", SymbolRegular.ArrowSync24, ControlAppearance.Primary);
        btnCheck.IsEnabled = !_updating;
        btnCheck.Click += async (_, _) => await RunCheckUpdateAsync();
        updBtns.Children.Add(btnCheck);

        if (_latestUpdate?.HasUpdate == true && !string.IsNullOrWhiteSpace(_latestUpdate.DownloadUrl))
        {
            var btnInstall = UiFactory.ActionBtn($"升级到 v{_latestUpdate.LatestVersion}", SymbolRegular.ArrowDownload24, ControlAppearance.Success);
            btnInstall.Margin = new Thickness(8, 0, 0, 0);
            btnInstall.IsEnabled = !_updating;
            btnInstall.Click += async (_, _) => await RunApplyUpdateAsync(_latestUpdate);
            updBtns.Children.Add(btnInstall);
        }

        var swAutoUpd = new ToggleSwitch { IsChecked = cfg.AutoCheckUpdates, OnContent = "开启", OffContent = "关闭" };
        swAutoUpd.Click += (_, _) =>
        {
            cfg.AutoCheckUpdates = swAutoUpd.IsChecked == true;
            AppConfigStore.Save();
        };

        var btnRepo = UiFactory.ActionBtn("更改仓库", null, ControlAppearance.Transparent, new Thickness(6, 4, 6, 4));
        btnRepo.Click += (_, _) =>
        {
            string? repo = AppDialogs.Input(_host, "设置 GitHub 更新仓库", "格式：owner/repo（例如 Starlevin/Tenon）", cfg.UpdateRepo);
            if (string.IsNullOrWhiteSpace(repo) || !repo.Contains('/')) return;
            cfg.UpdateRepo = repo.Trim();
            AppConfigStore.Save();
            Render();
        };

        _root.Children.Add(UiFactory.GroupedList(new UIElement[]
        {
            UiFactory.SettingRow("检查与升级", statusLine, updBtns),
            UiFactory.SettingRow("启动时自动检查新版本", "发现新 Release 时顶部轻提示，经校验 SHA-256 后平滑升级。", swAutoUpd),
            UiFactory.SettingRow("发布来源", $"https://github.com/{cfg.UpdateRepo}", btnRepo)
        }, margin: new Thickness(0, 0, 0, 22)));

        // 4. 维护与数据
        AddSectionHeader("维护与数据");
        var sysBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 12) };
        var btnWizard = UiFactory.ActionBtn("重新打开引导", SymbolRegular.Sparkle24);
        btnWizard.Click += (_, _) => { new OnboardingWindow(_host).ShowDialog(); _ = _host.RefreshAllAsync(); };
        var btnRepair = UiFactory.ActionBtn("环境自检与修复", SymbolRegular.Wrench24);
        btnRepair.Margin = new Thickness(8, 0, 0, 0);
        btnRepair.Click += async (_, _) =>
        {
            string msg = await RemoteTunnelService.RepairAllAsync();
            await _host.RefreshAllAsync();
            _host.ShowToast(msg);
        };
        var btnData = UiFactory.ActionBtn("打开数据目录", SymbolRegular.FolderOpen24);
        btnData.Margin = new Thickness(8, 0, 0, 0);
        btnData.Click += (_, _) =>
        {
            AppPaths.EnsureDataDir();
            Process.Start(new ProcessStartInfo("explorer.exe", AppPaths.DataDir) { UseShellExecute = true });
        };
        var btnExport = UiFactory.ActionBtn("导出配置", SymbolRegular.Save24);
        btnExport.Margin = new Thickness(8, 0, 0, 0);
        btnExport.Click += (_, _) => ExportConfig();
        sysBtns.Children.Add(btnWizard);
        sysBtns.Children.Add(btnRepair);
        sysBtns.Children.Add(btnData);
        sysBtns.Children.Add(btnExport);

        var pathInfo = UiFactory.MutedText($"独立数据目录：{AppPaths.DataDir}\n当前配对文件：{PairStore.ActivePath}", 11.5);
        pathInfo.Margin = new Thickness(0, 10, 0, 12);

        _root.Children.Add(UiFactory.GroupedList(new UIElement[] { sysBtns, pathInfo }));
    }

    private void AddSectionHeader(string text)
    {
        var head = UiFactory.SectionTitle(text);
        head.Margin = new Thickness(4, 0, 0, 8);
        _root.Children.Add(head);
    }

    private UIElement BuildFolderRow(AccessPolicy policy)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 12, 0, 12) };
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var labelStack = new StackPanel();
        var t = new TextBlock { Text = "允许访问的文件夹", FontSize = 13.5, FontWeight = FontWeights.Medium };
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        labelStack.Children.Add(t);
        labelStack.Children.Add(UiFactory.MutedText($"当前共 {policy.WritableRoots.Count} 个常用目录", 12));
        top.Children.Add(labelStack);

        var btnAdd = UiFactory.ActionBtn("添加", SymbolRegular.Add24);
        btnAdd.Click += (_, _) =>
        {
            string? path = AppDialogs.Input(_host, "添加允许访问的文件夹", "请输入完整文件夹路径：", Environment.GetFolderPath(Environment.SpecialFolder.Desktop));
            if (string.IsNullOrWhiteSpace(path)) return;
            if (!policy.WritableRoots.Contains(path.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                policy.WritableRoots.Add(path.Trim());
                AccessPolicyStore.Save(policy);
                Render();
            }
        };
        Grid.SetColumn(btnAdd, 1);
        top.Children.Add(btnAdd);
        sp.Children.Add(top);

        foreach (string dir in policy.WritableRoots)
        {
            var r = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            r.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var txt = new TextBlock { Text = dir, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            txt.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            r.Children.Add(txt);
            string capture = dir;
            var rm = UiFactory.ActionBtn("移除", null, ControlAppearance.Transparent, new Thickness(6, 2, 4, 2));
            rm.Click += (_, _) =>
            {
                policy.WritableRoots.RemoveAll(x => string.Equals(x, capture, StringComparison.OrdinalIgnoreCase));
                AccessPolicyStore.Save(policy);
                Render();
            };
            Grid.SetColumn(rm, 1);
            r.Children.Add(rm);
            sp.Children.Add(r);
        }
        return sp;
    }

    private async Task RunCheckUpdateAsync()
    {
        _updating = true;
        _updateStatus = "正在连接 GitHub 检查最新版本…";
        Render();
        try
        {
            var info = await UpdateService.CheckAsync();
            _latestUpdate = info;
            if (!string.IsNullOrWhiteSpace(info.ErrorMessage))
                _updateStatus = info.ErrorMessage;
            else if (info.HasUpdate)
                _updateStatus = $"发现新版本 v{info.LatestVersion}（当前 v{info.CurrentVersion}），点击右侧按钮即可一键更新。";
            else
                _updateStatus = $"当前已是最新版本 v{info.CurrentVersion}。";
        }
        finally
        {
            _updating = false;
            Render();
        }
    }

    private async Task RunApplyUpdateAsync(UpdateInfo info)
    {
        _updating = true;
        Render();
        try
        {
            var prog = new Progress<(string Stage, double Percent)>(p =>
            {
                _updateStatus = p.Stage;
                Render();
            });
            await UpdateService.DownloadAndApplyAsync(info, prog);
            _host.ShowToast("下载校验完成，正在自动重启升级…");
            await Task.Delay(600);
            _host.ExitApp();
        }
        catch (Exception ex)
        {
            _updateStatus = "更新失败：" + ex.Message;
            _host.ShowToast("更新失败：" + ex.Message, isError: true);
            _updating = false;
            Render();
        }
    }

    private void ExportConfig()
    {
        var dlg = new SaveFileDialog
        {
            Title = "导出 Tenon 偏好配置（不含密钥）",
            Filter = "JSON 文件 (*.json)|*.json",
            FileName = "tenon-config.json"
        };
        if (dlg.ShowDialog(_host) != true) return;
        File.WriteAllText(dlg.FileName, AppConfigStore.ExportSanitizedJson(), System.Text.Encoding.UTF8);
        _host.ShowToast("已导出脱敏配置");
    }
}
