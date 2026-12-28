using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using LinkDesk.Core;
using Microsoft.Win32;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LinkDesk.UI;

/// <summary>设置页：安全与权限 | 外观与通用 | 软件更新（GitHub 自动检查与一键更新） | 环境体检。</summary>
public sealed class SettingsPage : UserControl, ILinkDeskPage
{
    public string PageTitle => "设置";

    private readonly MainWindow _host;
    private readonly StackPanel _root = new() { Margin = new Thickness(0, 0, 16, 28) };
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

        // 1. 安全与文件夹权限
        var sec = new StackPanel();
        sec.Children.Add(UiFactory.SectionTitle("安全与权限"));
        var presetRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 6) };
        foreach (var (id, label) in new[] { ("readonly", "仅只读"), ("balanced", "均衡审批（推荐）"), ("full", "完全放开") })
        {
            var b = UiFactory.ActionBtn(label, null, cfg.SecurityPreset == id ? ControlAppearance.Primary : ControlAppearance.Secondary);
            b.Margin = new Thickness(0, 0, 8, 0);
            string key = id;
            b.Click += (_, _) =>
            {
                AccessPolicyStore.ApplyPreset(key);
                _host.ShowToast($"已切换安全模式：{label}");
                Render();
            };
            presetRow.Children.Add(b);
        }
        sec.Children.Add(UiFactory.SettingRow("默认权限预设", "一键切换所有已连接 AI 的操作边界。", presetRow));
        sec.Children.Add(UiFactory.Divider());

        var swApprove = new ToggleSwitch { IsChecked = policy.ApprovalEnabled, OnContent = "开启", OffContent = "关闭" };
        swApprove.Click += (_, _) =>
        {
            policy.ApprovalEnabled = swApprove.IsChecked == true;
            AccessPolicyStore.Save(policy);
            _host.ShowToast(policy.ApprovalEnabled ? "高危操作将先由你确认" : "已关闭操作前确认");
        };
        sec.Children.Add(UiFactory.SettingRow("高危操作审批", "运行命令、结束进程或启动软件前弹出确认提示。", swApprove));
        sec.Children.Add(UiFactory.Divider());

        var folderHead = new Grid { Margin = new Thickness(0, 4, 0, 8) };
        folderHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        folderHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        folderHead.Children.Add(UiFactory.MutedText("允许读写的常用文件夹：", 12.5));
        var btnAddDir = UiFactory.ActionBtn("添加文件夹", SymbolRegular.FolderAdd24);
        btnAddDir.Click += (_, _) =>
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
        Grid.SetColumn(btnAddDir, 1);
        folderHead.Children.Add(btnAddDir);
        sec.Children.Add(folderHead);

        foreach (string dir in policy.WritableRoots)
        {
            var r = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            r.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var txt = new TextBlock { Text = dir, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            txt.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            r.Children.Add(txt);
            string capture = dir;
            var rm = UiFactory.ActionBtn("移除", null, ControlAppearance.Transparent, new Thickness(8, 2, 8, 2));
            rm.Click += (_, _) =>
            {
                policy.WritableRoots.RemoveAll(x => string.Equals(x, capture, StringComparison.OrdinalIgnoreCase));
                AccessPolicyStore.Save(policy);
                Render();
            };
            Grid.SetColumn(rm, 1);
            r.Children.Add(rm);
            sec.Children.Add(r);
        }
        _root.Children.Add(UiFactory.Card(sec, margin: new Thickness(0, 0, 0, 18)));

        // 2. 外观与通用
        var gen = new StackPanel();
        gen.Children.Add(UiFactory.SectionTitle("外观与通用"));
        var themeToggle = new StackPanel { Orientation = Orientation.Horizontal };
        var bLight = UiFactory.ActionBtn("温暖浅色", SymbolRegular.WeatherSunny24, !ThemeService.IsDark ? ControlAppearance.Primary : ControlAppearance.Secondary);
        var bDark = UiFactory.ActionBtn("静谧深色", SymbolRegular.WeatherMoon24, ThemeService.IsDark ? ControlAppearance.Primary : ControlAppearance.Secondary);
        bDark.Margin = new Thickness(8, 0, 0, 0);
        bLight.Click += (_, _) => { ThemeService.Apply("light", _host); Render(); };
        bDark.Click += (_, _) => { ThemeService.Apply("dark", _host); Render(); };
        themeToggle.Children.Add(bLight);
        themeToggle.Children.Add(bDark);
        gen.Children.Add(UiFactory.SettingRow("界面外观", "清爽耐看的高对比度主题，立即生效。", themeToggle));
        gen.Children.Add(UiFactory.Divider());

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
        gen.Children.Add(UiFactory.SettingRow("开机自动启动", "登录 Windows 后静默驻留托盘，确保 AI 随时可连。", swAutoStart));
        gen.Children.Add(UiFactory.Divider());

        var swTray = new ToggleSwitch { IsChecked = cfg.MinimizeToTray, OnContent = "开启", OffContent = "关闭" };
        swTray.Click += (_, _) =>
        {
            cfg.MinimizeToTray = swTray.IsChecked == true;
            AppConfigStore.Save();
        };
        gen.Children.Add(UiFactory.SettingRow("关闭窗口时最小化到托盘", "防止误点关闭导致连接中断。", swTray));
        _root.Children.Add(UiFactory.Card(gen, margin: new Thickness(0, 0, 0, 18)));

        // 3. 自动检查更新（GitHub Releases）
        var upd = new StackPanel();
        upd.Children.Add(UiFactory.SectionTitle("软件更新"));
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
        upd.Children.Add(UiFactory.SettingRow($"版本更新（{cfg.UpdateRepo}）", statusLine, updBtns));
        upd.Children.Add(UiFactory.Divider());

        var swAutoUpd = new ToggleSwitch { IsChecked = cfg.AutoCheckUpdates, OnContent = "开启", OffContent = "关闭" };
        swAutoUpd.Click += (_, _) =>
        {
            cfg.AutoCheckUpdates = swAutoUpd.IsChecked == true;
            AppConfigStore.Save();
        };
        upd.Children.Add(UiFactory.SettingRow("启动时自动检查新版本", "发现 GitHub 新 Release 时在顶部轻提示，经你点击后校验 SHA-256 并平滑升级。", swAutoUpd));

        var btnRepo = UiFactory.ActionBtn("修改更新仓库", null, ControlAppearance.Transparent);
        btnRepo.Click += (_, _) =>
        {
            string? repo = AppDialogs.Input(_host, "设置 GitHub 更新仓库", "格式：owner/repo（例如 Starlevin/LinkDesk）", cfg.UpdateRepo);
            if (string.IsNullOrWhiteSpace(repo) || !repo.Contains('/')) return;
            cfg.UpdateRepo = repo.Trim();
            AppConfigStore.Save();
            Render();
        };
        upd.Children.Add(UiFactory.SettingRow("发布来源", $"https://github.com/{cfg.UpdateRepo}", btnRepo));
        _root.Children.Add(UiFactory.Card(upd, margin: new Thickness(0, 0, 0, 18)));

        // 4. 独立运行与维护
        var sys = new StackPanel();
        sys.Children.Add(UiFactory.SectionTitle("维护与数据"));
        var sysBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var btnWizard = UiFactory.ActionBtn("重新打开引导向导", SymbolRegular.Sparkle24);
        btnWizard.Click += (_, _) => { new OnboardingWindow(_host).ShowDialog(); _ = _host.RefreshAllAsync(); };
        var btnRepair = UiFactory.ActionBtn("一键环境自检与修复", SymbolRegular.Wrench24);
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
        sys.Children.Add(sysBtns);

        var pathHint = UiFactory.MutedText($"独立数据目录：{AppPaths.DataDir}\n当前配对记录：{PairStore.ActivePath}", 11.5);
        pathHint.Margin = new Thickness(0, 10, 0, 0);
        sys.Children.Add(pathHint);
        _root.Children.Add(UiFactory.Card(sys));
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
            Title = "导出 LinkDesk 偏好配置（不含密钥）",
            Filter = "JSON 文件 (*.json)|*.json",
            FileName = "linkdesk-config.json"
        };
        if (dlg.ShowDialog(_host) != true) return;
        File.WriteAllText(dlg.FileName, AppConfigStore.ExportSanitizedJson(), System.Text.Encoding.UTF8);
        _host.ShowToast("已导出脱敏配置");
    }
}
