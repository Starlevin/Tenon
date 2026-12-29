using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace LinkDesk.UI;

/// <summary>
/// WPF GPU 加速液态玻璃折射着色器（HLSL ps_3_0）。
/// 实时执行：SDF 圆角距离场 + 边缘凸透镜折射 + 轻量 RGB 色散 + 双层菲涅尔镜面高光。
/// </summary>
public sealed class LiquidGlassEffect : ShaderEffect
{
    private static readonly PixelShader SharedShader = new()
    {
        UriSource = new Uri("pack://application:,,,/Shaders/LiquidGlass.ps", UriKind.Absolute)
    };

    public static readonly DependencyProperty InputProperty =
        RegisterPixelShaderSamplerProperty("Input", typeof(LiquidGlassEffect), 0);

    public static readonly DependencyProperty CardSizeProperty =
        DependencyProperty.Register(nameof(CardSize), typeof(Size), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(new Size(320, 100), PixelShaderConstantCallback(0)));

    public static readonly DependencyProperty UvOriginProperty =
        DependencyProperty.Register(nameof(UvOrigin), typeof(Point), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(new Point(0, 0), PixelShaderConstantCallback(1)));

    public static readonly DependencyProperty UvScaleProperty =
        DependencyProperty.Register(nameof(UvScale), typeof(Point), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(new Point(0.3, 0.2), PixelShaderConstantCallback(2)));

    // 用 System.Windows.Media.Color 传 float4 给 HLSL 常量寄存器（WPF ShaderEffect 原生映射 r,g,b,a -> x,y,z,w）
    public static readonly DependencyProperty ParamsColorProperty =
        DependencyProperty.Register(nameof(ParamsColor), typeof(Color), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(Color.FromScRgb(0.006f, 14f, 24f, 0.028f), PixelShaderConstantCallback(3)));

    public static readonly DependencyProperty TintColorProperty =
        DependencyProperty.Register(nameof(TintColor), typeof(Color), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(Color.FromScRgb(0.55f, 0.14f, 0.15f, 0.18f), PixelShaderConstantCallback(4)));

    public static readonly DependencyProperty LightOptionsProperty =
        DependencyProperty.Register(nameof(LightOptions), typeof(Color), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(Color.FromScRgb(3.5f, 0.65f, 0.09f, 1.0f), PixelShaderConstantCallback(5)));

    public LiquidGlassEffect()
    {
        PixelShader = SharedShader;
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(CardSizeProperty);
        UpdateShaderValue(UvOriginProperty);
        UpdateShaderValue(UvScaleProperty);
        UpdateShaderValue(ParamsColorProperty);
        UpdateShaderValue(TintColorProperty);
        UpdateShaderValue(LightOptionsProperty);
    }

    public Brush Input
    {
        get => (Brush)GetValue(InputProperty);
        set => SetValue(InputProperty, value);
    }

    public Size CardSize
    {
        get => (Size)GetValue(CardSizeProperty);
        set => SetValue(CardSizeProperty, value);
    }

    public Point UvOrigin
    {
        get => (Point)GetValue(UvOriginProperty);
        set => SetValue(UvOriginProperty, value);
    }

    public Point UvScale
    {
        get => (Point)GetValue(UvScaleProperty);
        set => SetValue(UvScaleProperty, value);
    }

    /// <summary>寄存器 c3：r=圆角px, g=透镜边宽px, b=折射强度, a=RGB色散。</summary>
    public Color ParamsColor
    {
        get => (Color)GetValue(ParamsColorProperty);
        set => SetValue(ParamsColorProperty, value);
    }

    /// <summary>寄存器 c4：玻璃底色 rgb + 浓度 a。</summary>
    public Color TintColor
    {
        get => (Color)GetValue(TintColorProperty);
        set => SetValue(TintColorProperty, value);
    }

    /// <summary>寄存器 c5：r=边缘高光, g=镜面微光弧, b=是否深色(0/1), a=模糊步长px。</summary>
    public Color LightOptions
    {
        get => (Color)GetValue(LightOptionsProperty);
        set => SetValue(LightOptionsProperty, value);
    }

}

/// <summary>
/// 共享背景采样源管理器：让所有液态玻璃卡片低开销采样同一份底层背景，并在滚动或缩放时自动对齐 UV。
/// </summary>
public static class LiquidGlassHost
{
    public static FrameworkElement? BackdropElement { get; private set; }
    private static VisualBrush? _sharedBrush;

    public static void AttachBackdrop(FrameworkElement backdrop)
    {
        BackdropElement = backdrop;
        _sharedBrush = new VisualBrush(backdrop)
        {
            Stretch = Stretch.Fill,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top,
            ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
            ViewportUnits = BrushMappingMode.RelativeToBoundingBox
        };
    }

    public static Brush? GetSharedBrush() => _sharedBrush;

    /// <summary>为单个容器生成绑定底层采样源并自动对齐坐标的 GPU 液态玻璃底层矩形。</summary>
    public static UIElement? CreateRefractiveSurface(double cornerRadius = 14)
    {
        if (BackdropElement == null || _sharedBrush == null)
            return null;

        bool dark = ThemeService.IsDark;
        var effect = new LiquidGlassEffect
        {
            Input = _sharedBrush,
            // r=cornerRadius, g=bezelWidth, b=refractStrength, a=dispersion
            ParamsColor = Color.FromScRgb(0.008f, (float)cornerRadius, 28f, 0.036f),
            TintColor = dark
                ? Color.FromScRgb(0.56f, 0.115f, 0.12f, 0.145f)
                : Color.FromScRgb(0.66f, 0.985f, 0.99f, 0.998f),
            // r=softWrapGlow, g=sheenIntensity, b=isDark, a=blurStepPx
            LightOptions = dark
                ? Color.FromScRgb(4.0f, 0.085f, 0.028f, 1.0f)
                : Color.FromScRgb(4.0f, 0.11f, 0.055f, 0.0f)
        };

        // 使用矢量抗锯齿圆角 Border + Rectangle 渲染（确保任意高分屏下圆角 100% 丝滑无锯齿）
        var glassBorder = new Rectangle
        {
            RadiusX = cornerRadius,
            RadiusY = cornerRadius,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            IsHitTestVisible = false,
            Fill = Brushes.White,
            Effect = effect
        };

        Point lastOrigin = new(-1, -1);
        Point lastScale = new(-1, -1);
        Size lastSize = new(0, 0);

        void UpdateCoords()
        {
            var bg = BackdropElement;
            if (bg == null || glassBorder.ActualWidth < 2 || glassBorder.ActualHeight < 2 || bg.ActualWidth < 2 || bg.ActualHeight < 2)
                return;

            try
            {
                if (!glassBorder.IsVisible || !bg.IsVisible) return;
                var topLeft = glassBorder.TransformToAncestor(bg).Transform(new Point(0, 0));
                double ox = topLeft.X / bg.ActualWidth;
                double oy = topLeft.Y / bg.ActualHeight;
                double sx = glassBorder.ActualWidth / bg.ActualWidth;
                double sy = glassBorder.ActualHeight / bg.ActualHeight;

                if (Math.Abs(ox - lastOrigin.X) > 0.0005 || Math.Abs(oy - lastOrigin.Y) > 0.0005 ||
                    Math.Abs(sx - lastScale.X) > 0.0005 || Math.Abs(sy - lastScale.Y) > 0.0005 ||
                    Math.Abs(glassBorder.ActualWidth - lastSize.Width) > 0.5 || Math.Abs(glassBorder.ActualHeight - lastSize.Height) > 0.5)
                {
                    lastOrigin = new Point(ox, oy);
                    lastScale = new Point(sx, sy);
                    lastSize = new Size(glassBorder.ActualWidth, glassBorder.ActualHeight);

                    effect.CardSize = lastSize;
                    effect.UvOrigin = lastOrigin;
                    effect.UvScale = lastScale;
                }
            }
            catch { }
        }

        glassBorder.Loaded += (_, _) => UpdateCoords();
        glassBorder.SizeChanged += (_, _) => UpdateCoords();
        EventHandler layoutHandler = (_, _) => UpdateCoords();
        glassBorder.Loaded += (_, _) => glassBorder.LayoutUpdated += layoutHandler;
        glassBorder.Unloaded += (_, _) => glassBorder.LayoutUpdated -= layoutHandler;

        // 外层圆角裁剪容器，确保 ShaderEffect 输出严格跟随 14px 丝滑圆角
        var clipHost = new Border
        {
            CornerRadius = new CornerRadius(cornerRadius),
            Background = Brushes.Transparent,
            IsHitTestVisible = false,
            Child = glassBorder
        };
        clipHost.SizeChanged += (_, _) =>
        {
            if (clipHost.ActualWidth > 0 && clipHost.ActualHeight > 0)
            {
                clipHost.Clip = new RectangleGeometry(
                    new Rect(0, 0, clipHost.ActualWidth, clipHost.ActualHeight),
                    cornerRadius, cornerRadius);
            }
        };
        return clipHost;
    }
}
