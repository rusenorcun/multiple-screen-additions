using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ScreenAdditions.App;

internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;

    internal ContextMenuStrip Menu => _icon.ContextMenuStrip!;

    public TrayIcon(Settings settings, Func<bool> usingFallback, Action<bool> setEnabled, Action retry,
        Func<bool> elevatedAllowed, Action<bool> setElevatedAllowed, Action exit)
    {
        var enabled = new ToolStripMenuItem("Etkin") { CheckOnClick = true };
        enabled.Click += (_, _) => setEnabled(enabled.Checked);
        var autostart = new ToolStripMenuItem("Windows ile başlat") { CheckOnClick = true };
        autostart.Click += (_, _) => Autostart.Enabled = autostart.Checked;
        var elevated = new ToolStripMenuItem("Yönetici pencerelerini de taşı");
        elevated.Click += (_, _) => setElevatedAllowed(!elevated.Checked);
        var retryItem = new ToolStripMenuItem("Menü içi görünümü yeniden dene", null, (_, _) => retry());

        var menu = new ContextMenuStrip();
        menu.Items.AddRange([enabled, elevated, autostart, retryItem, new ToolStripSeparator(), new ToolStripMenuItem("Çıkış", null, (_, _) => exit())]);
        menu.Opening += (_, _) => Refresh();
        Refresh();
        _icon = new NotifyIcon { Icon = Draw(), Text = "Windows Screen Additions", ContextMenuStrip = menu, Visible = true };

        void Refresh()
        {
            enabled.Checked = settings.Enabled;
            elevated.Checked = elevatedAllowed();
            autostart.Checked = Autostart.Enabled;
            retryItem.Available = usingFallback();
        }
    }

    public void Notify(string text) => _icon.ShowBalloonTip(5000, "Windows Screen Additions", text, ToolTipIcon.Info);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }

    private static Icon Draw()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        using (var back = new SolidBrush(Color.FromArgb(120, 170, 220)))
        using (var front = new SolidBrush(Color.FromArgb(0, 120, 212)))
        using (var edge = new Pen(Color.White, 2))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillRectangle(back, 1, 4, 19, 14);
            g.FillRectangle(front, 11, 12, 20, 15);
            g.DrawRectangle(edge, 11, 12, 20, 15);
        }
        return Icon.FromHandle(bitmap.GetHicon());
    }
}
