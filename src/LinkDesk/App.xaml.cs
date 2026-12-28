using System.Windows;
using LinkDesk.Core;
using LinkDesk.UI;

namespace LinkDesk;

public partial class App : Application
{
    private Mutex? _singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool startInTray = e.Args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
        bool isPreview = e.Args.Any(a => a.Equals("--preview", StringComparison.OrdinalIgnoreCase));

        if (!isPreview)
        {
            _singleInstance = new Mutex(true, @"Local\LinkDeskSingleInstance", out bool createdNew);
            if (!createdNew)
            {
                Shutdown(0);
                return;
            }
        }

        AppPaths.EnsureDataDir();
        var cfg = AppConfigStore.Load();
        ThemeService.Apply(cfg.ThemeMode, null, persist: false);

        // 老用户零重新配对保护：检测到本机已有配对或旧版连接数据时，直接静默继承现有配置与权限
        if (!cfg.OnboardingCompleted && (PairStore.Read().Exists || AppPaths.HasLegacyInstallation()))
        {
            cfg.OnboardingCompleted = true;
            AppConfigStore.Save(cfg);
            AppLog.Write("检测到已有连接配置，已自动保留原有配对与权限策略");
        }

        if (!isPreview && !startInTray && !cfg.OnboardingCompleted)
        {
            var wizard = new OnboardingWindow();
            wizard.ShowDialog();
        }

        var win = new MainWindow(startInTray, isPreview);
        MainWindow = win;
        if (!startInTray)
            win.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
