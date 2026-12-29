using System.Windows;
using System.Windows.Media;
using LinkDesk.Core;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace LinkDesk.UI;

/// <summary>
/// Apple macOS 风格双主题引擎（Sequoia 灵感：雾灰浅色 / 曜石深色 + System Blue 单一强调色）。
/// 配合分组圆角卡片、极细 Hairline 边框与弥散环境微阴影，呈现干净通透的原生质感。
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

        string accentHex = dark ? "#0A84FF" : "#007AFF";
        string accentHoverHex = dark ? "#409CFF" : "#0066D6";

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
            r["CanvasBrush"] = Brush("#1C1C1E");
            r["SidebarBrush"] = Brush("#242426");
            r["TopBarBrush"] = Brush("#1C1C1E");
            r["SurfaceBrush"] = Brush("#2C2C2E");
            r["SurfaceSubtleBrush"] = Brush("#232325");
            r["SurfaceHoverBrush"] = Brush("#363639");
            r["SegmentTrackBrush"] = Brush("#3A3A3C");
            r["SegmentThumbBrush"] = Brush("#636366");
            r["BorderBrushSubtle"] = Brush("#3A3A3D");
            r["BorderBrushStrong"] = Brush("#48484A");
            r["HairlineBrush"] = Brush("#3D3D40");
            r["InputBrush"] = Brush("#232325");
            r["TextPrimaryBrush"] = Brush("#F5F5F7");
            r["TextSecondaryBrush"] = Brush("#AEAEB2");
            r["TextMutedBrush"] = Brush("#8E8E93");
            r["AccentBrush"] = Brush("#5EB1FF");
            r["AccentSoftBrush"] = Brush("#260A84FF");
            r["AccentTextBrush"] = Brush("#FFFFFF");
            // 覆盖 WPF-UI 深色主按钮/开关前景为纯白，更贴合 Apple System Blue
            r["TextOnAccentFillColorPrimaryBrush"] = Brush("#FFFFFF");
            r["AccentButtonForeground"] = Brush("#FFFFFF");
            r["AccentButtonForegroundPointerOver"] = Brush("#FFFFFF");
            r["ToggleSwitchKnobFillOn"] = Brush("#FFFFFF");
            r["ToggleSwitchKnobFillOnPointerOver"] = Brush("#FFFFFF");
            r["NavActiveBrush"] = Brush("#3A3A3D");
            r["NavHoverBrush"] = Brush("#2E2E31");
            r["OkBrush"] = Brush("#30D158");
            r["OkSoftBrush"] = Brush("#2230D158");
            r["WarnBrush"] = Brush("#FF9F0A");
            r["WarnSoftBrush"] = Brush("#22FF9F0A");
            r["DangerBrush"] = Brush("#FF453A");
            r["DangerSoftBrush"] = Brush("#22FF453A");
            r["InfoBannerBrush"] = Brush("#1A2D40");
            r["InfoBannerBorderBrush"] = Brush("#264A6E");
            r["ShadowColor"] = Color.FromArgb(65, 0, 0, 0);
        }
        else
        {
            r["CanvasBrush"] = Brush("#F5F5F7");
            r["SidebarBrush"] = Brush("#ECECEF");
            r["TopBarBrush"] = Brush("#F5F5F7");
            r["SurfaceBrush"] = Brush("#FFFFFF");
            r["SurfaceSubtleBrush"] = Brush("#F9F9FB");
            r["SurfaceHoverBrush"] = Brush("#F2F2F7");
            r["SegmentTrackBrush"] = Brush("#E5E5EA");
            r["SegmentThumbBrush"] = Brush("#FFFFFF");
            r["BorderBrushSubtle"] = Brush("#E5E5EA");
            r["BorderBrushStrong"] = Brush("#D1D1D6");
            r["HairlineBrush"] = Brush("#E8E8ED");
            r["InputBrush"] = Brush("#FFFFFF");
            r["TextPrimaryBrush"] = Brush("#1D1D1F");
            r["TextSecondaryBrush"] = Brush("#6E6E73");
            r["TextMutedBrush"] = Brush("#8E8E93");
            r["AccentBrush"] = Brush("#007AFF");
            r["AccentSoftBrush"] = Brush("#18007AFF");
            r["AccentTextBrush"] = Brush("#FFFFFF");
            r["NavActiveBrush"] = Brush("#FFFFFF");
            r["NavHoverBrush"] = Brush("#E1E1E6");
            r["OkBrush"] = Brush("#248A3D");
            r["OkSoftBrush"] = Brush("#E8F8EC");
            r["WarnBrush"] = Brush("#B25000");
            r["WarnSoftBrush"] = Brush("#FFF4E0");
            r["DangerBrush"] = Brush("#D70015");
            r["DangerSoftBrush"] = Brush("#FFEBEA");
            r["InfoBannerBrush"] = Brush("#EBF3FF");
            r["InfoBannerBorderBrush"] = Brush("#C5DDFF");
            r["ShadowColor"] = Color.FromArgb(14, 0, 0, 0);
        }

        // Apple 系统级语义彩色圆角图标色
        r["SysBlueBrush"] = Brush(dark ? "#0A84FF" : "#007AFF");
        r["SysGreenBrush"] = Brush(dark ? "#30D158" : "#34C759");
        r["SysOrangeBrush"] = Brush(dark ? "#FF9F0A" : "#FF9500");
        r["SysIndigoBrush"] = Brush(dark ? "#5E5CE6" : "#5856D6");
        r["SysGrayBrush"] = Brush(dark ? "#636366" : "#8E8E93");
        r["SysTealBrush"] = Brush(dark ? "#64D2FF" : "#32ADE6");

        var win = window ?? (Application.Current.MainWindow as FluentWindow);
        if (win != null)
        {
            win.Background = (Brush)r["CanvasBrush"];
        }

        ThemeChanged?.Invoke(dark);
    }
}
