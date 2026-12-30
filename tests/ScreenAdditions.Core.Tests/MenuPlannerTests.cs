using ScreenAdditions.Core;

namespace ScreenAdditions.Core.Tests;

public class MenuPlannerTests
{
    private const nint Here = 1, There = 2, Third = 3;

    private static WindowInfo Win(int handle, nint monitor, string app = "app", string? title = null) =>
        new(handle, title ?? $"Pencere {handle}", app, monitor);

    [Fact]
    public void Baska_ekranda_tek_pencere_dogrudan_tasinir()
    {
        var entry = Assert.Single(MenuPlanner.Build([Win(10, There), Win(11, Here)], "app", Here));
        Assert.Equal(MenuEntryKind.Action, entry.Kind);
        Assert.Equal("Bu ekrana getir", entry.Text);
        Assert.Equal([(nint)10], entry.Windows);
    }

    [Fact]
    public void Pencereler_zaten_bu_ekrandaysa_satir_yok() =>
        Assert.Empty(MenuPlanner.Build([Win(10, Here), Win(11, Here)], "app", Here));

    [Fact]
    public void Calismayan_uygulamada_satir_yok() =>
        Assert.Empty(MenuPlanner.Build([Win(10, There, "baska")], "app", Here));

    [Fact]
    public void Uygulama_kimligi_buyuk_kucuk_harfe_duyarsiz() =>
        Assert.Single(MenuPlanner.Build([Win(10, There, "Microsoft.Windows.Explorer")], "microsoft.windows.explorer", Here));

    [Fact]
    public void Cok_pencere_baslik_liste_ve_tumunu_getir_olur()
    {
        var plan = MenuPlanner.Build([Win(10, There), Win(11, Here), Win(12, Third)], "app", Here);
        Assert.Equal([MenuEntryKind.Header, MenuEntryKind.Window, MenuEntryKind.Window, MenuEntryKind.All], plan.Select(e => e.Kind));
        Assert.Equal(["Bu ekrana getir", "Pencere 10", "Pencere 12", "Tümünü getir"], plan.Select(e => e.Text));
        Assert.Equal([(nint)10, 12], plan[^1].Windows);
        Assert.Empty(plan[0].Windows);
    }

    [Fact]
    public void Sekizden_fazlasi_sayi_olarak_yazilir_ama_tumunu_getir_hepsini_kapsar()
    {
        var plan = MenuPlanner.Build(Enumerable.Range(1, 11).Select(i => Win(i, There)), "app", Here);
        Assert.Equal(8, plan.Count(e => e.Kind == MenuEntryKind.Window));
        var more = Assert.Single(plan, e => e.Kind == MenuEntryKind.More);
        Assert.Equal("+3 pencere daha", more.Text);
        Assert.Empty(more.Windows);
        Assert.Equal(11, plan[^1].Windows.Count);
    }
}
