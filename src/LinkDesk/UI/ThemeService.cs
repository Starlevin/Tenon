using System.Windows;
using System.Windows.Media;
using LinkDesk.Core;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace LinkDesk.UI;

/// <summary>
/// Apple macOS Sequoia + Liquid Glass 灵感双主题材质引擎（诚实说明：Windows 原生 WPF 近似实现）。
/// 结合 FluentWpfCore 1.0.6 真实 DWM Acrylic/Mica 玻璃基底、菲涅尔双边折射高光描边与极淡镜面光泽弧。
/// </summary>
public static class ThemeService
{
    public static event Action<bool>? ThemeChanged;

    public static bool IsDark { get; private set; }
    public static string CurrentGlassMode => AppConfigStore.Current.GlassMode is "mica" or "solid" ? AppConfigStore.Current.GlassMode : "liquid";
    public static bool IsGlassEnabled => CurrentGlassMode != "solid";

    public static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static SolidColorBrush Brush(string hex)
    {
        var b = new SolidColorBrush(Parse(hex));
        b.Freeze();
        return b;
    }

    public static void SetGlassMode(string mode, FluentWindow? window = null)
    {
        AppConfigStore.Current.GlassMode = mode is "mica" or "solid" ? mode : "liquid";
        AppConfigStore.Save();
        Apply(IsDark ? "dark" : "light", window, persist: false);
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

        string glassMode = CurrentGlassMode;
        bool isLiquid = glassMode == "liquid";
        bool isMica = glassMode == "mica";
        bool translucent = isLiquid || isMica;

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
            // 曜石深色 + 克制液态半透层次
            r["CanvasBrush"] = isLiquid ? Brush("#9C16181D") : (isMica ? Brush("#B8191B20") : Brush("#1C1C1E"));
            r["SidebarBrush"] = isLiquid ? Brush("#661E2026") : (isMica ? Brush("#8222242A") : Brush("#242426"));
            r["TopBarBrush"] = Brushes.Transparent;
            r["SurfaceBrush"] = isLiquid ? Brush("#7E2E3138") : (isMica ? Brush("#9E2B2D33") : Brush("#2C2C2E"));
            r["SurfaceSubtleBrush"] = translucent ? Brush("#5223252B") : Brush("#232325");
            r["SurfaceHoverBrush"] = translucent ? Brush("#9C3A3D47") : Brush("#363639");
            r["SegmentTrackBrush"] = translucent ? Brush("#663A3D45") : Brush("#3A3A3C");
            r["SegmentThumbBrush"] = translucent ? Brush("#CC636670") : Brush("#636366");
            r["BorderBrushSubtle"] = BuildLiquidRimBrush(dark: true, strong: false, enabled: translucent);
            r["BorderBrushStrong"] = BuildLiquidRimBrush(dark: true, strong: true, enabled: translucent);
            r["LiquidSheenBrush"] = isLiquid ? BuildSpecularSheen(dark: true) : Brushes.Transparent;
            r["HairlineBrush"] = translucent ? Brush("#28FFFFFF") : Brush("#3D3D40");
            r["InputBrush"] = translucent ? Brush("#661E2026") : Brush("#232325");
            r["TextPrimaryBrush"] = Brush("#F5F5F7");
            r["TextSecondaryBrush"] = Brush("#C2C3CA");
            r["TextMutedBrush"] = Brush("#94969F");
            r["AccentBrush"] = Brush("#5EB1FF");
            r["AccentSoftBrush"] = Brush("#2A0A84FF");
            r["AccentTextBrush"] = Brush("#FFFFFF");
            r["TextOnAccentFillColorPrimaryBrush"] = Brush("#FFFFFF");
            r["AccentButtonForeground"] = Brush("#FFFFFF");
            r["AccentButtonForegroundPointerOver"] = Brush("#FFFFFF");
            r["NavActiveBrush"] = translucent ? Brush("#30FFFFFF") : Brush("#3A3A3D");
            r["NavHoverBrush"] = translucent ? Brush("#18FFFFFF") : Brush("#2E2E31");
            r["OkBrush"] = Brush("#34D96A");
            r["OkSoftBrush"] = Brush("#2430D158");
            r["WarnBrush"] = Brush("#FFB020");
            r["WarnSoftBrush"] = Brush("#24FF9F0A");
            r["DangerBrush"] = Brush("#FF5A52");
            r["DangerSoftBrush"] = Brush("#24FF453A");
            r["InfoBannerBrush"] = Brush("#3A0A84FF");
            r["InfoBannerBorderBrush"] = Brush("#555EB1FF");
            r["ShadowColor"] = Color.FromArgb(isLiquid ? (byte)70 : (byte)55, 0, 0, 0);
        }
        else
        {
            // 雾白浅色 + 清透液态玻璃层次
            r["CanvasBrush"] = isLiquid ? Brush("#B0F2F4F8") : (isMica ? Brush("#C4F3F4F7") : Brush("#F5F5F7"));
            r["SidebarBrush"] = isLiquid ? Brush("#78FFFFFF") : (isMica ? Brush("#92EFEFF3") : Brush("#ECECEF"));
            r["TopBarBrush"] = Brushes.Transparent;
            r["SurfaceBrush"] = isLiquid ? Brush("#A8FFFFFF") : (isMica ? Brush("#C6FFFFFF") : Brush("#FFFFFF"));
            r["SurfaceSubtleBrush"] = translucent ? Brush("#70F7F8FA") : Brush("#F9F9FB");
            r["SurfaceHoverBrush"] = translucent ? Brush("#CCFFFFFF") : Brush("#F2F2F7");
            r["SegmentTrackBrush"] = translucent ? Brush("#26000000") : Brush("#E5E5EA");
            r["SegmentThumbBrush"] = translucent ? Brush("#F2FFFFFF") : Brush("#FFFFFF");
            r["BorderBrushSubtle"] = BuildLiquidRimBrush(dark: false, strong: false, enabled: translucent);
            r["BorderBrushStrong"] = BuildLiquidRimBrush(dark: false, strong: true, enabled: translucent);
            r["LiquidSheenBrush"] = isLiquid ? BuildSpecularSheen(dark: false) : Brushes.Transparent;
            r["HairlineBrush"] = translucent ? Brush("#1E000000") : Brush("#E8E8ED");
            r["InputBrush"] = translucent ? Brush("#C2FFFFFF") : Brush("#FFFFFF");
            r["TextPrimaryBrush"] = Brush("#1D1D1F");
            r["TextSecondaryBrush"] = Brush("#58585E");
            r["TextMutedBrush"] = Brush("#7A7A82");
            r["AccentBrush"] = Brush("#007AFF");
            r["AccentSoftBrush"] = Brush("#1C007AFF");
            r["AccentTextBrush"] = Brush("#FFFFFF");
            r["NavActiveBrush"] = translucent ? Brush("#D8FFFFFF") : Brush("#FFFFFF");
            r["NavHoverBrush"] = translucent ? Brush("#60FFFFFF") : Brush("#E1E1E6");
            r["OkBrush"] = Brush("#1F7E36");
            r["OkSoftBrush"] = Brush("#E2F6E7");
            r["WarnBrush"] = Brush("#A34A00");
            r["WarnSoftBrush"] = Brush("#FFF1D6");
            r["DangerBrush"] = Brush("#C40014");
            r["DangerSoftBrush"] = Brush("#FFE5E3");
            r["InfoBannerBrush"] = Brush("#C8E6F2FF");
            r["InfoBannerBorderBrush"] = Brush("#909AC7FF");
            r["ShadowColor"] = Color.FromArgb(isLiquid ? (byte)24 : (byte)14, 0, 12, 32);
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
            win.Background = translucent ? Brushes.Transparent : (Brush)r["CanvasBrush"];
            ApplyWindowMaterial(win, dark, glassMode);
        }

        ThemeChanged?.Invoke(dark);
    }

    /// <summary>挂载 FluentWpfCore 真实 Windows DWM Acrylic / Mica 窗口级玻璃材质。</summary>
    public static void ApplyWindowMaterial(Window win, bool dark, string glassMode)
    {
        try
        {
            var matType = glassMode switch
            {
                "mica" => FluentWpfCore.Interop.MaterialType.Mica,
                "solid" => FluentWpfCore.Interop.MaterialType.None,
                _ => FluentWpfCore.Interop.MaterialType.Acrylic
            };

            Color tint = dark
                ? Color.FromArgb(glassMode == "liquid" ? (byte)155 : (byte)215, 22, 24, 30)
                : Color.FromArgb(glassMode == "liquid" ? (byte)165 : (byte)220, 242, 244, 248);

            var wm = new FluentWpfCore.AttachedProperties.WindowMaterial
            {
                MaterialMode = matType,
                IsDarkMode = dark,
                UseWindowComposition = matType == FluentWpfCore.Interop.MaterialType.Acrylic,
                CompositonColor = tint
            };
            FluentWpfCore.AttachedProperties.WindowMaterial.SetWindowCorner(win, FluentWpfCore.Interop.MaterialApis.WindowCorner.Round);
            FluentWpfCore.AttachedProperties.WindowMaterial.SetMaterial(win, wm);
        }
        catch (Exception ex)
        {
            AppLog.Write("挂载 DWM 液态玻璃材质失败: " + ex.Message);
        }
    }

    /// <summary>液态玻璃菲涅尔双边折射高光描边（左上晶莹高光 → 中段通透 → 右下柔光反射）。</summary>
    private static Brush BuildLiquidRimBrush(bool dark, bool strong, bool enabled)
    {
        if (!enabled)
            return Brush(dark ? (strong ? "#48484A" : "#3A3A3D") : (strong ? "#D1D1D6" : "#E5E5EA"));

        Color topLeft = dark
            ? Color.FromArgb(strong ? (byte)115 : (byte)78, 255, 255, 255)
            : Color.FromArgb(strong ? (byte)245 : (byte)220, 255, 255, 255);
        Color mid = dark
            ? Color.FromArgb(strong ? (byte)42 : (byte)26, 190, 220, 255)
            : Color.FromArgb(strong ? (byte)75 : (byte)42, 160, 195, 235);
        Color bottomRight = dark
            ? Color.FromArgb(strong ? (byte)78 : (byte)52, 255, 255, 255)
            : Color.FromArgb(strong ? (byte)135 : (byte)96, 180, 192, 210);

        var grad = new LinearGradientBrush(
            new GradientStopCollection
            {
                new(topLeft, 0.0),
                new(mid, 0.50),
                new(bottomRight, 1.0)
            },
            new Point(0, 0), new Point(1, 1));
        grad.Freeze();
        return grad;
    }

    /// <summary>极其克制的液态玻璃顶部镜面微光弧（Specular Sheen），不干扰文字可读性。</summary>
    private static Brush BuildSpecularSheen(bool dark)
    {
        byte aTop = dark ? (byte)24 : (byte)108;
        byte aMid = dark ? (byte)6 : (byte)24;
        var grad = new LinearGradientBrush(
            new GradientStopCollection
            {
                new(Color.FromArgb(aTop, 255, 255, 255), 0.0),
                new(Color.FromArgb(aMid, 255, 255, 255), 0.28),
                new(Color.FromArgb(0, 255, 255, 255), 0.62)
            },
            new Point(0.15, 0), new Point(0.6, 1));
        grad.Freeze();
        return grad;
    }
}
