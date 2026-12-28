using System.Windows;
using System.Windows.Media;
using LinkDesk.Core;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace LinkDesk.UI;

/// <summary>
/// 极简商业级双主题引擎（温暖浅色 / 静谧深色）。
/// 单一深海青强调色、克制中性灰阶、极细边框，摒弃浮夸光球与重阴影。
/// </summary>
public static class ThemeService
{
    public static event Action<bool>? ThemeChanged;

    public static bool IsDark { get; private set; }

    public static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static SolidColorBrush Brush(string hex)
    {
        var b = new SolidColorBrush(Parse(hex));
        b.Freeze();
        return b;
    }

    public static void Apply(string mode, FluentWindow? window = null, bool persist = true)
    {
        bool dark = string.Equals(mode, "dark", StringComparison.OrdinalIgnoreCase);
        IsDark = dark;

        if (persist)
        {
            AppConfigStore.Current.ThemeMode = dark ? "dark" : "light";
            AppConfigStore.Save();
        }

        string accentHex = dark ? "#2DD4BF" : "#0F766E";
        string accentHoverHex = dark ? "#5EEAD4" : "#115E59";

        try
        {
            ApplicationThemeManager.Apply(
                dark ? ApplicationTheme.Dark : ApplicationTheme.Light,
                WindowBackdropType.None,
                false);
            ApplicationAccentColorManager.Apply(Parse(accentHex), Parse(accentHoverHex), Parse(accentHex), Parse(accentHex));
        }
        catch (Exception ex)
        {
            AppLog.Write("应用系统主题失败: " + ex.Message);
        }

        var r = Application.Current.Resources;
        if (dark)
        {
            r["CanvasBrush"] = Brush("#111214");
            r["SidebarBrush"] = Brush("#141518");
            r["TopBarBrush"] = Brush("#141518");
            r["SurfaceBrush"] = Brush("#191B1F");
            r["SurfaceSubtleBrush"] = Brush("#1F2126");
            r["SurfaceHoverBrush"] = Brush("#26282E");
            r["BorderBrushSubtle"] = Brush("#2A2C33");
            r["BorderBrushStrong"] = Brush("#3B3E47");
            r["InputBrush"] = Brush("#15171A");
            r["TextPrimaryBrush"] = Brush("#F2F2F3");
            r["TextSecondaryBrush"] = Brush("#A7A9B2");
            r["TextMutedBrush"] = Brush("#747781");
            r["AccentBrush"] = Brush("#2DD4BF");
            r["AccentSoftBrush"] = Brush("#1E2DD4BF");
            r["AccentTextBrush"] = Brush("#0A1D1B");
            r["NavActiveBrush"] = Brush("#23252C");
            r["NavHoverBrush"] = Brush("#1B1D22");
            r["OkBrush"] = Brush("#34D399");
            r["OkSoftBrush"] = Brush("#1E34D399");
            r["WarnBrush"] = Brush("#FBBF24");
            r["WarnSoftBrush"] = Brush("#1EFBBF24");
            r["DangerBrush"] = Brush("#F87171");
            r["DangerSoftBrush"] = Brush("#1EF87171");
            r["InfoBannerBrush"] = Brush("#17282A");
            r["InfoBannerBorderBrush"] = Brush("#254A48");
        }
        else
        {
            r["CanvasBrush"] = Brush("#F7F6F3");
            r["SidebarBrush"] = Brush("#F1F0EC");
            r["TopBarBrush"] = Brush("#F7F6F3");
            r["SurfaceBrush"] = Brush("#FFFFFF");
            r["SurfaceSubtleBrush"] = Brush("#FAF9F7");
            r["SurfaceHoverBrush"] = Brush("#F2F1ED");
            r["BorderBrushSubtle"] = Brush("#E6E4DF");
            r["BorderBrushStrong"] = Brush("#D4D1C9");
            r["InputBrush"] = Brush("#FFFFFF");
            r["TextPrimaryBrush"] = Brush("#18181B");
            r["TextSecondaryBrush"] = Brush("#52525B");
            r["TextMutedBrush"] = Brush("#7E7D78");
            r["AccentBrush"] = Brush("#0F766E");
            r["AccentSoftBrush"] = Brush("#140F766E");
            r["AccentTextBrush"] = Brush("#FFFFFF");
            r["NavActiveBrush"] = Brush("#FFFFFF");
            r["NavHoverBrush"] = Brush("#E8E6E1");
            r["OkBrush"] = Brush("#15803D");
            r["OkSoftBrush"] = Brush("#ECFDF3");
            r["WarnBrush"] = Brush("#B45309");
            r["WarnSoftBrush"] = Brush("#FEF3C7");
            r["DangerBrush"] = Brush("#B91C1C");
            r["DangerSoftBrush"] = Brush("#FEE2E2");
            r["InfoBannerBrush"] = Brush("#E6F4F2");
            r["InfoBannerBorderBrush"] = Brush("#BEE0DC");
        }

        var win = window ?? (Application.Current.MainWindow as FluentWindow);
        if (win != null)
        {
            win.Background = (Brush)r["CanvasBrush"];
        }

        ThemeChanged?.Invoke(dark);
    }
}
