using ScreenAdditions.Core;

namespace ScreenAdditions.Core.Tests;

public class HookHealthTests
{
    [Fact]
    public void Arka_arkaya_uc_basarisizlikta_yedege_gecer()
    {
        var h = new HookHealth();
        h.Miss(); h.Miss();
        Assert.False(h.ShouldFallBack);
        h.Miss();
        Assert.True(h.ShouldFallBack);
    }

    [Fact]
    public void Basari_basarisizlik_sayacini_sifirlar()
    {
        var h = new HookHealth();
        h.Miss(); h.Miss(); h.Success(); h.Miss();
        Assert.False(h.ShouldFallBack);
    }

    [Fact]
    public void Iki_cokme_arada_basari_olsa_da_yedege_gecirir()
    {
        var h = new HookHealth();
        h.Crash(); h.Success(); h.Crash();
        Assert.True(h.ShouldFallBack);
    }

    [Fact]
    public void Sifirlama_yeniden_denemeye_izin_verir()
    {
        var h = new HookHealth();
        h.Crash(); h.Crash(); h.Reset();
        Assert.False(h.ShouldFallBack);
    }
}
