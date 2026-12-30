using ScreenAdditions.Core;

namespace ScreenAdditions.Core.Tests;

public class MenuProtocolTests
{
    [Fact]
    public void Menu_tek_satirlik_iletiye_donusur() =>
        Assert.Equal("menu\t7\thBu ekrana getir\twRapor\taTümünü getir\n", MenuProtocol.FormatMenu(7,
        [
            new(MenuEntryKind.Header, "Bu ekrana getir", []),
            new(MenuEntryKind.Window, "Rapor", [1]),
            new(MenuEntryKind.All, "Tümünü getir", [1, 2]),
        ]));

    [Fact]
    public void Haber_iletisi_tek_basina_bir_satirdir() => Assert.Equal("expect\t7\n", MenuProtocol.FormatExpect(7));

    [Fact]
    public void Bos_menu_de_gonderilebilir() => Assert.Equal("menu\t3\n", MenuProtocol.FormatMenu(3, []));

    [Fact]
    public void Pencere_adindaki_denetim_karakterleri_iletiyi_bozmaz()
    {
        var line = MenuProtocol.FormatMenu(1, [new(MenuEntryKind.Window, "a\tb\r\nc\0d", [1])]);
        Assert.Equal("menu\t1\twa b  c d\n", line);
    }

    [Fact]
    public void Uzun_ad_kisaltilir_ve_emoji_ortasindan_bolunmez()
    {
        var line = MenuProtocol.FormatMenu(1, [new(MenuEntryKind.Window, new string('x', 198) + "😀" + new string('y', 50), [1])]);
        Assert.Equal("menu\t1\tw" + new string('x', 198) + "…\n", line);
    }

    [Theory]
    [InlineData("ready", HookMessageKind.Ready, 0, 0)]
    [InlineData("shown\t5", HookMessageKind.Shown, 5, 0)]
    [InlineData("late\t5", HookMessageKind.Late, 5, 0)]
    [InlineData("click\t5\t2", HookMessageKind.Click, 5, 2)]
    public void Gecerli_iletiler_okunur(string line, HookMessageKind kind, int seq, int index)
    {
        var m = MenuProtocol.Parse(line);
        Assert.NotNull(m);
        Assert.Equal((kind, seq, index), (m.Kind, m.Sequence, m.Index));
    }

    [Theory]
    [InlineData("")]
    [InlineData("click\t5")]
    [InlineData("click\t5\t-1")]
    [InlineData("click\tx\t1")]
    [InlineData("shown")]
    [InlineData("bilinmeyen\t1")]
    public void Bozuk_iletiler_yok_sayilir(string line) => Assert.Null(MenuProtocol.Parse(line));

    [Fact]
    public void Hata_metni_tasinir() => Assert.Equal("80004005", MenuProtocol.Parse("error\t80004005")!.Text);
}
