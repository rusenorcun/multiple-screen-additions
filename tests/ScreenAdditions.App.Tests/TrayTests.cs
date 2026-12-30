using System.Windows.Forms;
using Microsoft.Win32;

namespace ScreenAdditions.App.Tests;

public class TrayTests
{
    [Theory, InlineData(false), InlineData(true)]
    public void Yeniden_dene_yalnizca_yedek_gorunumde_cikar(bool fallback)
    {
        using var tray = new TrayIcon(new Settings(), () => fallback, _ => { }, () => { }, () => false, _ => { }, () => { });
        Assert.Equal(fallback, Item(tray, "Menü içi görünümü yeniden dene").Available);
    }

    [Fact]
    public void Etkin_secenegi_durumu_bildirir()
    {
        bool? state = null;
        using var tray = new TrayIcon(new Settings { Enabled = true }, () => false, value => state = value, () => { }, () => false, _ => { }, () => { });
        Assert.True(((ToolStripMenuItem)Item(tray, "Etkin")).Checked);
        Item(tray, "Etkin").PerformClick();
        Assert.False(state);
    }

    [Theory, InlineData(false), InlineData(true)]
    public void Yonetici_secenegi_mevcut_durumun_tersini_ister(bool allowed)
    {
        bool? requested = null;
        using var tray = new TrayIcon(new Settings(), () => false, _ => { }, () => { }, () => allowed, value => requested = value, () => { });
        var item = (ToolStripMenuItem)Item(tray, "Yönetici pencerelerini de taşı");
        Assert.Equal(allowed, item.Checked);
        item.PerformClick();
        Assert.Equal(!allowed, requested);
    }

    [Fact]
    public void Windows_ile_baslat_kaydi_eklenir_ve_silinir()
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        object? original = key.GetValue("WindowsScreenAdditions");
        try
        {
            Autostart.Enabled = true;
            Assert.True(Autostart.Enabled);
            Assert.Equal($"\"{Environment.ProcessPath}\"", key.GetValue("WindowsScreenAdditions"));
            Autostart.Enabled = false;
            Assert.Null(key.GetValue("WindowsScreenAdditions"));
        }
        finally
        {
            if (original is not null) key.SetValue("WindowsScreenAdditions", original);
        }
    }

    private static ToolStripItem Item(TrayIcon tray, string text) => tray.Menu.Items.Cast<ToolStripItem>().Single(i => i.Text == text);
}
