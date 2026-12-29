using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Wpf.Ui.Controls;
using Button = Wpf.Ui.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LinkDesk.UI;

/// <summary>
/// Apple macOS 风格组件工厂：
/// - 分组圆角卡片（14px 大圆角 + Hairline 边框 + 极淡弥散环境微阴影）
/// - Grouped Inset List（内嵌分割线列表）
/// - Segmented Control（苹果式灰轨白滑块分段切换器）
/// - System Settings 彩色圆角小方格图标
/// </summary>
public static class UiFactory
{
    public static DropShadowEffect SoftCardShadow()
    {
        var color = Application.Current.Resources["ShadowColor"] is Color c
            ? c
            : Color.FromArgb(14, 0, 0, 0);
        return new DropShadowEffect
        {
            Color = color,
            BlurRadius = 16,
            ShadowDepth = 2,
            Direction = 270,
            Opacity = 1.0
        };
    }

    public static TextBlock PageTitle(string text)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 26,
            FontWeight = FontWeights.Bold
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        return tb;
    }

    public static TextBlock PageSubtitle(string text)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 13,
            Margin = new Thickness(0, 4, 0, 0),
            TextWrapping = TextWrapping.Wrap
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        return tb;
    }

    public static TextBlock SectionTitle(string text)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(4, 0, 0, 0)
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        return tb;
    }

    public static TextBlock MutedText(string text, double size = 12)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = size,
            TextWrapping = TextWrapping.Wrap
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        return tb;
    }

    public static Grid PageHeader(string title, string subtitle, params FrameworkElement[] actions)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 22) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel();
        left.Children.Add(PageTitle(title));
        left.Children.Add(PageSubtitle(subtitle));
        grid.Children.Add(left);

        if (actions.Length > 0)
        {
            var right = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            for (int i = 0; i < actions.Length; i++)
            {
                if (i > 0) actions[i].Margin = new Thickness(8, 0, 0, 0);
                right.Children.Add(actions[i]);
            }
            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
        }
        return grid;
    }

    public static Border Card(UIElement child, Thickness? padding = null, Thickness? margin = null, bool subtle = false, bool shadow = true)
    {
        var pad = padding ?? new Thickness(20);
        bool glass = ThemeService.CurrentGlassMode == "liquid" && !subtle;
        UIElement? refractiveLayer = glass ? LiquidGlassHost.CreateRefractiveSurface(14) : null;

        if (refractiveLayer != null)
        {
            // GPU 真液态玻璃：底层实时采样折射色散着色器 + 上层清晰锐利内容
            var outer = new Grid { Margin = margin ?? new Thickness(0) };
            outer.Children.Add(refractiveLayer);

            var contentPad = new Border
            {
                Child = child,
                Padding = pad,
                CornerRadius = new CornerRadius(14),
                Background = Brushes.Transparent
            };
            outer.Children.Add(contentPad);

            var wrapper = new Border
            {
                Child = outer,
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                Background = Brushes.Transparent,
                Margin = margin ?? new Thickness(0),
                SnapsToDevicePixels = true
            };
            // 柔和细腻的 WPF 原生矢量菲涅尔描边（告别锐利金属硬框）
            wrapper.SetResourceReference(Border.BorderBrushProperty, "BorderBrushSubtle");
            outer.Margin = new Thickness(0);
            if (shadow)
                wrapper.Effect = SoftCardShadow();
            return wrapper;
        }

        var border = new Border
        {
            Child = child,
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = pad,
            Margin = margin ?? new Thickness(0),
            SnapsToDevicePixels = true,
            ClipToBounds = true
        };
        border.SetResourceReference(Border.BackgroundProperty, subtle ? "SurfaceSubtleBrush" : "SurfaceBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "BorderBrushSubtle");
        if (shadow && !subtle)
            border.Effect = SoftCardShadow();
        return border;
    }

    /// <summary>macOS System Settings 标志性的 Grouped Inset List 容器。</summary>
    public static Border GroupedList(IEnumerable<UIElement> rows, double dividerIndent = 0, Thickness? margin = null)
    {
        var stack = new StackPanel();
        var list = rows.ToList();
        for (int i = 0; i < list.Count; i++)
        {
            stack.Children.Add(list[i]);
            if (i < list.Count - 1)
            {
                var sep = new Border
                {
                    Height = 1,
                    Margin = new Thickness(dividerIndent, 0, 0, 0),
                    Opacity = 0.85
                };
                sep.SetResourceReference(Border.BackgroundProperty, "HairlineBrush");
                stack.Children.Add(sep);
            }
        }
        return Card(stack, padding: new Thickness(18, 4, 18, 4), margin: margin);
    }

    /// <summary>macOS 风格 Segmented Control（灰底轨道 + 浮起高亮胶囊滑块）。</summary>
    public static Border SegmentedControl(
        IReadOnlyList<(string Id, string Label)> options,
        string activeId,
        Action<string> onSelect)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (id, label) in options)
        {
            bool active = string.Equals(id, activeId, StringComparison.OrdinalIgnoreCase);
            var text = new TextBlock
            {
                Text = label,
                FontSize = 12.5,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            text.SetResourceReference(TextBlock.ForegroundProperty, active ? "TextPrimaryBrush" : "TextSecondaryBrush");

            var seg = new Border
            {
                Child = text,
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(2),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            if (active)
            {
                seg.SetResourceReference(Border.BackgroundProperty, "SegmentThumbBrush");
                seg.Effect = new DropShadowEffect
                {
                    Color = Color.FromArgb(ThemeService.IsDark ? (byte)60 : (byte)22, 0, 0, 0),
                    BlurRadius = 6,
                    ShadowDepth = 1,
                    Direction = 270
                };
            }
            else
            {
                seg.Background = Brushes.Transparent;
            }
            string capture = id;
            seg.MouseLeftButtonUp += (_, _) => onSelect(capture);
            row.Children.Add(seg);
        }

        var track = new Border
        {
            Child = row,
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        track.SetResourceReference(Border.BackgroundProperty, "SegmentTrackBrush");
        return track;
    }

    /// <summary>苹果克制风格状态标签（去除厚重胶囊圆圈，改为细腻微圆角与清晰语义字色）。</summary>
    public static Border StatusBadge(string text, string bgKey, string fgKey)
    {
        var lbl = new TextBlock
        {
            Text = text,
            FontSize = 11.5,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center
        };
        lbl.SetResourceReference(TextBlock.ForegroundProperty, fgKey);

        var pill = new Border
        {
            Child = lbl,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 3, 8, 3),
            VerticalAlignment = VerticalAlignment.Center
        };
        pill.SetResourceReference(Border.BackgroundProperty, bgKey);
        return pill;
    }

    /// <summary>Apple System Settings 风格彩色圆角小方格图标。</summary>
    public static Border AppleGlyph(SymbolRegular symbol, string bgBrushKey, double size = 28, double radius = 7)
    {
        var icon = new SymbolIcon
        {
            Symbol = symbol,
            FontSize = size * 0.56,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var box = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(radius),
            Child = icon,
            VerticalAlignment = VerticalAlignment.Center
        };
        box.SetResourceReference(Border.BackgroundProperty, bgBrushKey);
        return box;
    }

    public static Border IconTile(SymbolRegular symbol, string bgKey, string fgKey, double size = 38)
    {
        var icon = new SymbolIcon
        {
            Symbol = symbol,
            FontSize = size * 0.50,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        icon.SetResourceReference(Control.ForegroundProperty, fgKey);

        var tile = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.27),
            Child = icon,
            VerticalAlignment = VerticalAlignment.Center
        };
        tile.SetResourceReference(Border.BackgroundProperty, bgKey);
        return tile;
    }

    public static Button ActionBtn(
        string text,
        SymbolRegular? icon = null,
        ControlAppearance appearance = ControlAppearance.Secondary,
        Thickness? padding = null)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (icon.HasValue)
        {
            sp.Children.Add(new SymbolIcon
            {
                Symbol = icon.Value,
                FontSize = 14,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
        }
        sp.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 12.5,
            FontWeight = appearance == ControlAppearance.Primary ? FontWeights.SemiBold : FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center
        });

        var btn = new Button
        {
            Content = sp,
            Appearance = appearance,
            Padding = padding ?? new Thickness(13, 6.5, 13, 6.5),
            CornerRadius = new CornerRadius(8),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        if (appearance == ControlAppearance.Transparent)
        {
            btn.BorderThickness = new Thickness(0);
            btn.Background = Brushes.Transparent;
        }
        else if (appearance == ControlAppearance.Primary)
        {
            btn.Foreground = Brushes.White;
            if (sp.Children.Count > 0 && sp.Children[0] is SymbolIcon symIcon)
                symIcon.Foreground = Brushes.White;
            foreach (var ch in sp.Children)
                if (ch is TextBlock tb) tb.Foreground = Brushes.White;
        }
        return btn;
    }

    public static Border Divider()
    {
        var b = new Border { Height = 1, Margin = new Thickness(0, 12, 0, 12) };
        b.SetResourceReference(Border.BackgroundProperty, "HairlineBrush");
        return b;
    }

    public static FrameworkElement SettingRow(string title, string description, FrameworkElement control)
    {
        var grid = new Grid { Margin = new Thickness(0, 12, 0, 12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
        var t = new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.Medium };
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        var d = new TextBlock { Text = description, FontSize = 12, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
        d.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        left.Children.Add(t);
        left.Children.Add(d);
        grid.Children.Add(left);

        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        return grid;
    }

    public static Border EmptyState(SymbolRegular icon, string title, string description, FrameworkElement? action = null)
    {
        var sp = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(24, 34, 24, 34)
        };
        var sym = new SymbolIcon
        {
            Symbol = icon,
            FontSize = 32,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 10)
        };
        sym.SetResourceReference(Control.ForegroundProperty, "TextMutedBrush");
        var t = new TextBlock
        {
            Text = title,
            FontSize = 14.5,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        var d = new TextBlock
        {
            Text = description,
            FontSize = 12.5,
            Margin = new Thickness(0, 4, 0, action != null ? 14 : 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 380
        };
        d.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");

        sp.Children.Add(sym);
        sp.Children.Add(t);
        sp.Children.Add(d);
        if (action != null)
        {
            action.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(action);
        }
        return Card(sp, padding: new Thickness(12), subtle: true, shadow: false);
    }

    public static SymbolRegular ConnectorIcon(string id) => id switch
    {
        "gemini" => SymbolRegular.Sparkle24,
        "muse" => SymbolRegular.Phone24,
        "antigravity" => SymbolRegular.Code24,
        "claude" => SymbolRegular.Chat24,
        "codex" => SymbolRegular.WindowConsole20,
        "cursor" => SymbolRegular.Cursor24,
        "windsurf" => SymbolRegular.Globe24,
        _ => SymbolRegular.PlugConnected24
    };

    public static string ConnectorColorKey(string id) => id switch
    {
        "gemini" => "SysBlueBrush",
        "muse" => "SysIndigoBrush",
        "antigravity" => "SysTealBrush",
        "claude" => "SysOrangeBrush",
        "codex" => "SysGrayBrush",
        "cursor" => "SysGreenBrush",
        "windsurf" => "SysBlueBrush",
        _ => "SysGrayBrush"
    };
}
