using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LinkDesk.Core;
using LinkDesk.UI;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LinkDesk;

public interface ILinkDeskPage
{
    string PageTitle { get; }
    Task ActivateAsync();
    void Render();
}

public partial class MainWindow : FluentWindow
{
    private readonly LocalEngineClient _engine = new();
    private readonly List<(string Title, SymbolRegular Icon, string ColorKey, Func<UserControl> Factory)> _defs;
    private readonly List<UserControl?> _pages = new();
    private readonly List<RadioButton> _navButtons = new();
    private readonly DispatcherTimer _healthTimer;
    private readonly DispatcherTimer _toastTimer;
    private readonly TrayService? _tray;
    private readonly bool _previewMode;

    private bool _exiting;
    private bool _trayHintShown;
    private bool _refreshing;
    private int _engineFailCount;
    private bool? _lastReportedOnline;
    private int _currentIndex = -1;
    private UpdateInfo? _pendingUpdate;

    public bool EngineOnline { get; private set; }
    public RemoteChannelSnapshot ChannelSnapshot { get; private set; } = new();

    public MainWindow(bool startHidden = false, bool previewMode = false)
    {
        _previewMode = previewMode;
        InitializeComponent();

        VersionLabel.Text = $"v{UpdateService.GetCurrentVersion()}";

        _defs = new()
        {
            ("主页", SymbolRegular.Home24, "SysBlueBrush", () => new HomePage(this)),
            ("连接", SymbolRegular.PlugConnected24, "SysGreenBrush", () => new ConnectionsPage(this)),
            ("动态与控制", SymbolRegular.History24, "SysOrangeBrush", () => new ActivityPage(this)),
            ("设置", SymbolRegular.Settings24, "SysGrayBrush", () => new SettingsPage(this))
        };

        for (int i = 0; i < _defs.Count; i++)
        {
            _pages.Add(null);
            int idx = i;
            var def = _defs[i];
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var glyph = UiFactory.AppleGlyph(def.Icon, def.ColorKey, 24, 6);
            glyph.Margin = new Thickness(0, 0, 11, 0);
            row.Children.Add(glyph);
            row.Children.Add(new TextBlock { Text = def.Title, VerticalAlignment = VerticalAlignment.Center });

            var btn = new RadioButton
            {
                Style = (Style)FindResource("SidebarNavStyle"),
                Content = row
            };
            btn.Click += (_, _) => Navigate(idx);
            _navButtons.Add(btn);
            NavPanel.Children.Add(btn);
        }

        ThemeService.ThemeChanged += OnThemeChanged;
        OnThemeChanged(ThemeService.IsDark);

        if (!_previewMode)
        {
            _tray = new TrayService(
                onOpen: () => Dispatcher.BeginInvoke(ShowFromTray),
                onTogglePause: () => Dispatcher.BeginInvoke(() =>
                {
                    AppConfigStore.Current.GlobalEnabled = !AppConfigStore.Current.GlobalEnabled;
                    AppConfigStore.Save();
                    ShowToast(AppConfigStore.Current.GlobalEnabled ? "已恢复连接" : "已暂停全部连接", isWarning: !AppConfigStore.Current.GlobalEnabled);
                    RenderCurrentPage();
                }),
                onCheckUpdate: () => Dispatcher.BeginInvoke(() => { ShowFromTray(); Navigate(3); _ = CheckUpdateSilentlyAsync(forceNotify: true); }),
                onExit: () => Dispatcher.BeginInvoke(ExitApp));
        }

        _healthTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _healthTimer.Tick += (_, _) => _ = RefreshAllAsync();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            var anim = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
            anim.Completed += (_, _) => ToastBar.Visibility = Visibility.Collapsed;
            ToastBar.BeginAnimation(OpacityProperty, anim);
        };

        Loaded += async (_, _) =>
        {
            LiquidGlassHost.AttachBackdrop(BackdropLayer);
            ApplyLiquidChrome();
            Navigate(0);
            _healthTimer.Start();
            await RefreshAllAsync();
            if (!_previewMode && AppConfigStore.Current.AutoCheckUpdates)
            {
                await Task.Delay(2200);
                _ = CheckUpdateSilentlyAsync();
            }
        };

        // Ctrl+K 全局快捷命令面板 & 拖放媒体文件即生成限时播放直链
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.K &&
                (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) != 0)
            {
                e.Handled = true;
                OpenCommandPalette();
            }
        };
        DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        Drop += async (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                await ShareAndCopyFileAsync(files[0]);
        };

        Closed += (_, _) =>
        {
            ThemeService.ThemeChanged -= OnThemeChanged;
            _healthTimer.Stop();
            _toastTimer.Stop();
            _tray?.Dispose();
        };
    }

    public void Navigate(int index)
    {
        if (index < 0 || index >= _defs.Count) return;
        _currentIndex = index;
        _navButtons[index].IsChecked = true;

        var page = _pages[index] ??= _defs[index].Factory();
        PageHost.Content = page;
        PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0.15, 1, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        PageSlide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });

        if (page is ILinkDeskPage lp)
            _ = lp.ActivateAsync();
    }

    public void OpenCommandPalette()
    {
        new CommandPaletteWindow(this).ShowDialog();
    }

    public void ToggleGlobalEnabled()
    {
        AppConfigStore.Current.GlobalEnabled = !AppConfigStore.Current.GlobalEnabled;
        AppConfigStore.Save();
        try { PairStore.SetDesktopEnabled(AppConfigStore.Current.GlobalEnabled); } catch { }
        ShowToast(AppConfigStore.Current.GlobalEnabled ? "已恢复 AI 连接" : "已暂停全部 AI 连接",
            isWarning: !AppConfigStore.Current.GlobalEnabled);
        RenderCurrentPage();
    }

    public Task CheckUpdateSilentlyPublicAsync() => CheckUpdateSilentlyAsync(forceNotify: true);

    public void PromptShareLocalMedia()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择要生成限时播放直链的图片 / 视频 / 音频",
            Filter = "媒体文件|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif;*.mp4;*.mkv;*.mov;*.avi;*.webm;*.mp3;*.wav;*.m4a;*.flac|所有文件|*.*"
        };
        if (dlg.ShowDialog(this) == true)
            _ = ShareAndCopyFileAsync(dlg.FileName);
    }

    public async Task ShareAndCopyFileAsync(string path)
    {
        try
        {
            var res = await MediaShareClient.ShareFileAsync(path, 15);
            try { Clipboard.SetText(res.Url); } catch { }
            ShowToast($"已复制 15 分钟播放直链：{res.Name}");
            AppDialogs.ShowSecret(this, "限时媒体直链已生成",
                $"文件：{res.Name}（{res.SizeMb} MB，{res.TtlMinutes} 分钟后自动失效，支持浏览器直接播放与拖动进度条）：",
                res.Url);
        }
        catch (Exception ex)
        {
            ShowToast("生成直链失败：" + ex.Message, isError: true);
        }
    }

    public void RenderCurrentPage()
    {
        if (_currentIndex >= 0 && _currentIndex < _pages.Count && _pages[_currentIndex] is ILinkDeskPage lp)
            lp.Render();
    }

    public async Task RefreshAllAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            bool pingOk = false;
            string? failReason = null;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    await _engine.PingAsync().ConfigureAwait(false);
                    pingOk = true;
                    break;
                }
                catch (Exception ex)
                {
                    failReason = ex.Message;
                    if (attempt == 0) await Task.Delay(600).ConfigureAwait(false);
                }
            }

            // 防抖：瞬时卡顿或高负载换页单次超时不立即判为离线，连续 2 轮失败才展示“等待本机引擎”
            bool ok;
            if (pingOk)
            {
                if (_engineFailCount > 0 || _lastReportedOnline == false)
                    AppLog.Write("本机引擎恢复在线");
                _engineFailCount = 0;
                ok = true;
            }
            else
            {
                _engineFailCount++;
                ok = _lastReportedOnline == true && _engineFailCount < 2;
                if (!ok && _lastReportedOnline != false)
                    AppLog.Write($"本机引擎探测连续失败({_engineFailCount}次): {failReason}");
                else if (ok)
                    AppLog.Write($"本机引擎瞬时探测超时(已防抖忽略): {failReason}");
            }

            _lastReportedOnline = ok;
            var snap = await RemoteTunnelService.InspectAsync().ConfigureAwait(false);
            EngineOnline = ok;
            ChannelSnapshot = snap;

            Dispatcher.Invoke(() =>
            {
                StatusDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,
                    ok ? "OkBrush" : "WarnBrush");
                StatusLabel.Text = ok ? "运行正常" : "等待本机引擎";
                RenderCurrentPage();
            });
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task CheckUpdateSilentlyAsync(bool forceNotify = false)
    {
        var info = await UpdateService.CheckAsync();
        if (!info.HasUpdate)
        {
            if (forceNotify)
                ShowToast(string.IsNullOrEmpty(info.ErrorMessage) ? $"已是最新版本 v{info.CurrentVersion}" : info.ErrorMessage);
            return;
        }

        if (!forceNotify && AppConfigStore.Current.SkippedVersion == info.LatestVersion)
            return;

        _pendingUpdate = info;
        Dispatcher.Invoke(() =>
        {
            UpdateBannerText.Text = $"发现 Tenon 新版本 v{info.LatestVersion}（当前 v{info.CurrentVersion}），支持校验后一键升级。";
            UpdateBanner.Visibility = Visibility.Visible;
        });
    }

    private void OnUpdateNowClick(object sender, RoutedEventArgs e)
    {
        UpdateBanner.Visibility = Visibility.Collapsed;
        Navigate(3);
        if (_pendingUpdate != null)
            ShowToast($"可在「软件更新」中一键升级到 v{_pendingUpdate.LatestVersion}");
    }

    private void OnDismissUpdateClick(object sender, RoutedEventArgs e)
    {
        UpdateBanner.Visibility = Visibility.Collapsed;
        if (_pendingUpdate != null)
        {
            AppConfigStore.Current.SkippedVersion = _pendingUpdate.LatestVersion;
            AppConfigStore.Save();
        }
    }

    private void OnToggleThemeClick(object sender, RoutedEventArgs e)
    {
        ThemeService.Apply(ThemeService.IsDark ? "light" : "dark", this);
        RenderCurrentPage();
    }

    private void ApplyLiquidChrome()
    {
        try
        {
            bool isLiquid = ThemeService.CurrentGlassMode == "liquid";
            ThemeService.ApplyWindowMaterial(this, ThemeService.IsDark, ThemeService.CurrentGlassMode);

            // 极净大尺度丝绸极光环境光斑（彻底移除多余圆点，凸显纯净液态玻璃折射）
            var orbA = ThemeService.IsDark
                ? System.Windows.Media.Color.FromArgb(150, 32, 108, 215)
                : System.Windows.Media.Color.FromArgb(125, 118, 184, 255);
            var orbB = ThemeService.IsDark
                ? System.Windows.Media.Color.FromArgb(120, 38, 152, 188)
                : System.Windows.Media.Color.FromArgb(115, 138, 218, 240);
            var orbC = ThemeService.IsDark
                ? System.Windows.Media.Color.FromArgb(95, 88, 110, 224)
                : System.Windows.Media.Color.FromArgb(95, 182, 202, 255);

            AmbientOrbA.Fill = new System.Windows.Media.RadialGradientBrush(orbA, System.Windows.Media.Colors.Transparent);
            AmbientOrbB.Fill = new System.Windows.Media.RadialGradientBrush(orbB, System.Windows.Media.Colors.Transparent);
            AmbientOrbC.Fill = new System.Windows.Media.RadialGradientBrush(orbC, System.Windows.Media.Colors.Transparent);
            AmbientOrbA.Visibility = ThemeService.IsGlassEnabled ? Visibility.Visible : Visibility.Collapsed;
            AmbientOrbB.Visibility = ThemeService.IsGlassEnabled ? Visibility.Visible : Visibility.Collapsed;
            AmbientOrbC.Visibility = isLiquid ? Visibility.Visible : Visibility.Collapsed;
            BackdropMesh.Visibility = Visibility.Collapsed;

            BlurredBackground.WPF.BlurredBackground.SetBlurRadius(SidebarBorder, isLiquid ? 26 : 16);
            BlurredBackground.WPF.BlurredBackground.SetMerging(SidebarBorder, 0.55);
            BlurredBackground.WPF.BlurredBackground.SetEnableBlur(SidebarBorder, isLiquid);
        }
        catch (Exception ex)
        {
            AppLog.Write("挂载液态玻璃侧栏失败: " + ex.Message);
        }
    }

    private void OnThemeChanged(bool isDark)
    {
        Dispatcher.BeginInvoke(() =>
        {
            ThemeToggleIcon.Symbol = isDark ? SymbolRegular.WeatherSunny24 : SymbolRegular.WeatherMoon24;
            WindowTitleBar.ApplicationTheme = isDark
                ? Wpf.Ui.Appearance.ApplicationTheme.Dark
                : Wpf.Ui.Appearance.ApplicationTheme.Light;
            WindowTitleBar.ButtonsForeground = (System.Windows.Media.Brush)Application.Current.Resources["TextPrimaryBrush"];
            if (IsLoaded) ApplyLiquidChrome();
        });
    }

    public void ShowToast(string message, bool isError = false, bool isWarning = false)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => ShowToast(message, isError, isWarning));
            return;
        }
        ToastText.Text = message;
        ToastDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,
            isError ? "DangerBrush" : (isWarning ? "WarnBrush" : "OkBrush"));
        ToastBar.Visibility = Visibility.Visible;
        ToastBar.BeginAnimation(OpacityProperty, null);
        ToastBar.Opacity = 1;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_previewMode && !_exiting && AppConfigStore.Current.MinimizeToTray)
        {
            e.Cancel = true;
            Hide();
            ShowInTaskbar = false;
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                _tray?.ShowTip("Tenon 仍在后台运行", "双击系统托盘图标可重新打开主界面。");
            }
            return;
        }
        base.OnClosing(e);
    }

    public void ShowFromTray()
    {
        ShowInTaskbar = true;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    public void ExitApp()
    {
        _exiting = true;
        _tray?.Dispose();
        Application.Current.Shutdown(0);
    }
}
