using System.Windows;
using System.Windows.Controls;
using LinkDesk.Core;
using Wpf.Ui.Controls;
using Button = Wpf.Ui.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace LinkDesk.UI;

/// <summary>轻量原生对话框（保持极简商业风与当前浅/深色主题一致）。</summary>
public static class AppDialogs
{
    public static bool Confirm(Window owner, string title, string message, string okText = "确认", bool danger = false)
    {
        var win = CreateShell(owner, title, 430);
        var stack = new StackPanel { Margin = new Thickness(22, 18, 22, 20) };

        var body = new TextBlock
        {
            Text = message,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            Margin = new Thickness(0, 0, 0, 20)
        };
        body.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        stack.Children.Add(body);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = UiFactory.ActionBtn("取消");
        cancel.Click += (_, _) => { win.DialogResult = false; win.Close(); };
        var ok = UiFactory.ActionBtn(okText, null, danger ? ControlAppearance.Danger : ControlAppearance.Primary);
        ok.Margin = new Thickness(8, 0, 0, 0);
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        btns.Children.Add(cancel);
        btns.Children.Add(ok);
        stack.Children.Add(btns);

        win.Content = stack;
        return win.ShowDialog() == true;
    }

    public static string? Input(Window owner, string title, string label, string defaultValue = "")
    {
        var win = CreateShell(owner, title, 460);
        var stack = new StackPanel { Margin = new Thickness(22, 18, 22, 20) };

        var lbl = new TextBlock
        {
            Text = label,
            FontSize = 13,
            Margin = new Thickness(0, 0, 0, 8),
            TextWrapping = TextWrapping.Wrap
        };
        lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        stack.Children.Add(lbl);

        var tb = new TextBox { Text = defaultValue, Margin = new Thickness(0, 0, 0, 18) };
        stack.Children.Add(tb);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = UiFactory.ActionBtn("取消");
        cancel.Click += (_, _) => { win.DialogResult = false; win.Close(); };
        var ok = UiFactory.ActionBtn("确定", null, ControlAppearance.Primary);
        ok.Margin = new Thickness(8, 0, 0, 0);
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        btns.Children.Add(cancel);
        btns.Children.Add(ok);
        stack.Children.Add(btns);

        win.Content = stack;
        win.Loaded += (_, _) => { tb.Focus(); tb.SelectAll(); };
        return win.ShowDialog() == true ? tb.Text : null;
    }

    public static void ShowSecret(Window owner, string title, string hint, string content)
    {
        var win = CreateShell(owner, title, 520);
        var stack = new StackPanel { Margin = new Thickness(22, 18, 22, 20) };

        var h = new TextBlock
        {
            Text = hint,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        };
        h.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        stack.Children.Add(h);

        var box = new System.Windows.Controls.TextBox
        {
            Text = content,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"),
            FontSize = 12,
            MinHeight = 96,
            MaxHeight = 220,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 0, 0, 16)
        };
        box.SetResourceReference(Control.BackgroundProperty, "SurfaceSubtleBrush");
        box.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
        box.SetResourceReference(Control.BorderBrushProperty, "BorderBrushSubtle");
        stack.Children.Add(box);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var copy = UiFactory.ActionBtn("复制内容", SymbolRegular.Copy24, ControlAppearance.Primary);
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(content); copy.Content = "已复制"; } catch { }
        };
        var close = UiFactory.ActionBtn("关闭");
        close.Margin = new Thickness(8, 0, 0, 0);
        close.Click += (_, _) => win.Close();
        btns.Children.Add(copy);
        btns.Children.Add(close);
        stack.Children.Add(btns);

        win.Content = stack;
        win.ShowDialog();
    }

    /// <summary>展示某个 AI 客户端的 3 步极简连接弹窗。</summary>
    public static void ShowConnectorGuide(Window owner, AiConnectorItem item, Action onChanged)
    {
        var win = CreateShell(owner, $"连接 {item.Name}", 560);
        var stack = new StackPanel { Margin = new Thickness(24, 20, 24, 22) };

        var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        top.Children.Add(UiFactory.IconTile(UiFactory.ConnectorIcon(item.Id), "AccentSoftBrush", "AccentBrush", 42));
        var meta = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = item.Name, FontSize = 16, FontWeight = FontWeights.SemiBold };
        name.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        var tag = UiFactory.MutedText(item.Tagline, 12.5);
        meta.Children.Add(name);
        meta.Children.Add(tag);
        top.Children.Add(meta);
        stack.Children.Add(top);

        var hint = new TextBlock
        {
            Text = item.SetupHint,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            Margin = new Thickness(0, 0, 0, 12)
        };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        stack.Children.Add(hint);

        if (!string.IsNullOrWhiteSpace(item.ConfigFilePath))
        {
            var pathTxt = UiFactory.MutedText($"配置文件：{item.ConfigFilePath}", 11.5);
            pathTxt.Margin = new Thickness(0, 0, 0, 8);
            stack.Children.Add(pathTxt);
        }

        var codeBox = new System.Windows.Controls.TextBox
        {
            Text = item.CopySnippet,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"),
            FontSize = 12,
            MinHeight = 84,
            MaxHeight = 200,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 0, 0, 18)
        };
        codeBox.SetResourceReference(Control.BackgroundProperty, "SurfaceSubtleBrush");
        codeBox.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
        codeBox.SetResourceReference(Control.BorderBrushProperty, "BorderBrushSubtle");
        stack.Children.Add(codeBox);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var btnCopy = UiFactory.ActionBtn("复制", SymbolRegular.Copy24);
        btnCopy.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(item.CopySnippet);
                btnCopy.Content = "已复制";
            }
            catch { }
        };
        btns.Children.Add(btnCopy);

        if (item.SupportsAutoWrite && !string.IsNullOrWhiteSpace(item.ConfigFilePath))
        {
            var btnWrite = UiFactory.ActionBtn("一键写入配置", SymbolRegular.CheckmarkCircle24, ControlAppearance.Primary);
            btnWrite.Margin = new Thickness(8, 0, 0, 0);
            btnWrite.Click += (_, _) =>
            {
                if (!Confirm(win, "确认写入配置", $"将把本机操作引擎无损合并到：\n{item.ConfigFilePath}\n\n（原文件会自动备份为 .bak，不影响已有其他 MCP。）", "立即写入"))
                    return;
                try
                {
                    AiConnectorService.AutoWriteJsonConfig(item.ConfigFilePath!);
                    onChanged();
                    win.Close();
                }
                catch (Exception ex)
                {
                    Confirm(win, "写入失败", ex.Message, "知道了");
                }
            };
            btns.Children.Add(btnWrite);
        }

        var btnClose = UiFactory.ActionBtn("完成");
        btnClose.Margin = new Thickness(8, 0, 0, 0);
        btnClose.Click += (_, _) => win.Close();
        btns.Children.Add(btnClose);
        stack.Children.Add(btns);

        win.Content = stack;
        win.ShowDialog();
    }

    private static Window CreateShell(Window owner, string title, double width)
    {
        var win = new Window
        {
            Title = title,
            Width = width,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI")
        };
        win.SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
        return win;
    }
}
