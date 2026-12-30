using ScreenAdditions.Core;

namespace ScreenAdditions.Core.Tests;

public class PlacementCalculatorTests
{
    private static MonitorInfo Mon(int x, int y, int w, int h, double scale = 1, int taskbar = 48) =>
        new(1, new(x, y, x + w, y + h), new(x, y, x + w, y + h - taskbar), scale);

    private static readonly MonitorInfo Main = Mon(0, 0, 2560, 1440);
    private static readonly MonitorInfo Raised = Mon(2560, -572, 2560, 1440);

    [Fact]
    public void Ayni_boyutlu_ekranda_goreli_konum_ve_boyut_korunur() =>
        Assert.Equal(new PixelRect(2660, -372, 3460, 228),
            PlacementCalculator.Map(new(100, 200, 900, 800), Main, Raised, resizable: true));

    [Fact]
    public void Negatif_koordinatli_ekrandan_geri_donus_ayni_yeri_verir()
    {
        var there = PlacementCalculator.Map(new(100, 200, 900, 800), Main, Raised, true);
        Assert.Equal(new PixelRect(100, 200, 900, 800), PlacementCalculator.Map(there, Raised, Main, true));
    }

    [Fact]
    public void Kucuk_ekranda_oranli_kuculur() =>
        Assert.Equal(new PixelRect(-1280, 0, -640, 672),
            PlacementCalculator.Map(new(0, 0, 1280, 1392), Main, Mon(-1280, 0, 1280, 720), true));

    [Fact]
    public void Tam_ekran_pencere_hedefin_tamamini_kaplar() =>
        Assert.Equal(Raised.Bounds, PlacementCalculator.Map(Main.Bounds, Main, Raised, true));

    [Fact]
    public void Boyutu_degismeyen_pencere_boyutunu_korur_ve_sigar()
    {
        var r = PlacementCalculator.Map(new(2100, 1000, 2500, 1300), Main, Mon(-1280, 0, 1280, 720), resizable: false);
        Assert.Equal((400, 300), (r.Width, r.Height));
        Assert.Equal((0, 672), (r.Right, r.Bottom));
    }

    [Fact]
    public void Boyutu_degismeyen_pencere_olcek_farkina_gore_buyur()
    {
        var r = PlacementCalculator.Map(new(100, 100, 500, 400), Main, Mon(2560, 0, 3840, 2160, scale: 1.5), resizable: false);
        Assert.Equal((600, 450), (r.Width, r.Height));
    }

    [Fact]
    public void Ekrandan_tasan_pencere_hedefte_iceri_alinir()
    {
        var r = PlacementCalculator.Map(new(-300, 1200, 700, 1700), Main, Raised, true);
        Assert.Equal((2560, 820), (r.Left, r.Bottom));
        Assert.Equal((1000, 500), (r.Width, r.Height));
    }

    [Fact]
    public void Sigmayan_sabit_boyutlu_pencerenin_ust_kosesi_gorunur_kalir()
    {
        var target = Mon(-800, 0, 800, 600);
        var r = PlacementCalculator.Map(new(0, 0, 1200, 900), Main, target, resizable: false);
        Assert.Equal((-800, 0), (r.Left, r.Top));
    }
}
