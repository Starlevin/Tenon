using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Wpf.Ui.Controls;
using Button = Wpf.Ui.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LinkDesk.UI;

/// <summary>统一 UI 构件工厂：确保全应用保持一致的留白、圆角（12/8px）、字阶与边框质感。</summary>
public static class UiFactory
{
    public static TextBlock PageTitle(string text)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 24,
            FontWeight = FontWeights.SemiBold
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
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        return tb;
    }

    public static TextBlock SectionTitle(string text)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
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
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 22) };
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

    public static Border Card(UIElement child, Thickness? padding = null, Thickness? margin = null, bool subtle = false)
    {
        var border = new Border
        {
            Child = child,
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = padding ?? new Thickness(20),
            Margin = margin ?? new Thickness(0)
        };
        border.SetResourceReference(Border.BackgroundProperty, subtle ? "SurfaceSubtleBrush" : "SurfaceBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "BorderBrushSubtle");
        return border;
    }

    public static Border StatusBadge(string text, string bgKey, string fgKey)
    {
        var dot = new Ellipse
        {
            Width = 6,
            Height = 6,
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        dot.SetResourceReference(Shape.FillProperty, fgKey);

        var lbl = new TextBlock
        {
            Text = text,
            FontSize = 11.5,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center
        };
        lbl.SetResourceReference(TextBlock.ForegroundProperty, fgKey);

        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(dot);
        sp.Children.Add(lbl);

        var pill = new Border
        {
            Child = sp,
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(9, 4, 10, 4),
            VerticalAlignment = VerticalAlignment.Center
        };
        pill.SetResourceReference(Border.BackgroundProperty, bgKey);
        return pill;
    }

    public static Border IconTile(SymbolRegular symbol, string bgKey, string fgKey, double size = 38)
    {
        var icon = new SymbolIcon
        {
            Symbol = symbol,
            FontSize = size * 0.48,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        icon.SetResourceReference(Control.ForegroundProperty, fgKey);

        var tile = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(10),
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
                FontSize = 15,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
        }
        sp.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 12.5,
            FontWeight = appearance == ControlAppearance.Primary ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center
        });

        var btn = new Button
        {
            Content = sp,
            Appearance = appearance,
            Padding = padding ?? new Thickness(13, 7, 13, 7),
            CornerRadius = new CornerRadius(8),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        if (appearance == ControlAppearance.Transparent)
        {
            btn.BorderThickness = new Thickness(0);
            btn.Background = System.Windows.Media.Brushes.Transparent;
        }
        return btn;
    }

    public static Border Divider()
    {
        var b = new Border { Height = 1, Margin = new Thickness(0, 14, 0, 14) };
        b.SetResourceReference(Border.BackgroundProperty, "BorderBrushSubtle");
        return b;
    }

    public static FrameworkElement SettingRow(string title, string description, FrameworkElement control)
    {
        var grid = new Grid { Margin = new Thickness(0, 8, 0, 8) };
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
            FontSize = 30,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 10)
        };
        sym.SetResourceReference(Control.ForegroundProperty, "TextMutedBrush");
        var t = new TextBlock
        {
            Text = title,
            FontSize = 14,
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
        return Card(sp, padding: new Thickness(12), subtle: true);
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
}
