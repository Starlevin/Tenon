using System.Drawing;
using Forms = System.Windows.Forms;

namespace LinkDesk.Core;

/// <summary>系统托盘图标服务（支持双击唤起、暂停全部连接、检查更新、退出）。</summary>
public sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;

    public TrayService(Action onOpen, Action onTogglePause, Action onCheckUpdate, Action onExit)
    {
        Icon appIcon;
        string icoPath = Path.Combine(AppContext.BaseDirectory, "moon.ico");
        appIcon = File.Exists(icoPath) ? new Icon(icoPath) : SystemIcons.Application;

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开 LinkDesk", null, (_, _) => onOpen());
        menu.Items.Add("暂停 / 恢复全部连接", null, (_, _) => onTogglePause());
        menu.Items.Add("检查更新", null, (_, _) => onCheckUpdate());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => onExit());

        _icon = new Forms.NotifyIcon
        {
            Icon = appIcon,
            Text = "LinkDesk · AI 电脑连接中心",
            ContextMenuStrip = menu,
            Visible = true
        };
        _icon.DoubleClick += (_, _) => onOpen();
    }

    public void ShowTip(string title, string message)
    {
        try
        {
            _icon.ShowBalloonTip(2600, title, message, Forms.ToolTipIcon.Info);
        }
        catch { }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
