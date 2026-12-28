using System.Drawing;
using System.Windows.Forms;
using DesktopPetVoice.Interop;

namespace DesktopPetVoice.Services;

/// <summary>系统托盘图标与气泡提示。</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _icon;

    public TrayIcon(Action openManagement, Action exit)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("打开管理窗口", null, (_, _) => openManagement());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => exit());

        _icon = LoadIcon();
        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "DesktopPetVoice",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) openManagement();
        };
    }

    public void Notify(string message, bool warning = false)
    {
        try
        {
            _notifyIcon.ShowBalloonTip(
                2500,
                "DesktopPetVoice",
                message,
                warning ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }
        catch
        {
            // 通知失败不影响主流程。
        }
    }

    private static Icon LoadIcon()
    {
        try
        {
            var resource = System.Windows.Application.GetResourceStream(
                new Uri("pack://application:,,,/Assets/DesktopPetVoiceIcon.ico"));
            if (resource?.Stream is not null)
            {
                using var stream = resource.Stream;
                return new Icon(stream, SystemInformation.SmallIconSize);
            }
        }
        catch
        {
            // 图标资源不可用时退回程序内绘制的同款图形，保证托盘图标仍然可用。
        }

        return CreateFallbackIcon();
    }

    private static Icon CreateFallbackIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);
            using var body = new SolidBrush(Color.FromArgb(255, 91, 140, 255));
            using var dot = new SolidBrush(Color.White);
            graphics.FillEllipse(body, 2, 2, 28, 28);
            graphics.FillEllipse(dot, 12, 12, 8, 8);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var temporary = Icon.FromHandle(handle);
            return (Icon)temporary.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(handle);
        }
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        var menu = _notifyIcon.ContextMenuStrip;
        _notifyIcon.Dispose();
        _icon.Dispose();
        menu?.Dispose();
    }
}
