using System.Globalization;
using System.Text;

namespace ScreenAdditions.Core;

public enum HookMessageKind { Ready, Shown, Late, Click, Error }

public sealed record HookMessage(HookMessageKind Kind, int Sequence = 0, int Index = 0, string Text = "");

/// <summary>ShellHook ile konuşulan, sekmeyle ayrılmış, satır başına bir ileti olan metin biçimi.</summary>
public static class MenuProtocol
{
    private const int MaxText = 200;

    /// <summary>
    /// Tıklama anında gönderilir; menü, aynı sıra numaralı <see cref="FormatMenu"/> iletisi gelene kadar açılmayı kısa süre
    /// bekler. Bu yüzden ardından her durumda bir menü iletisi gönderilmelidir.
    /// </summary>
    public static string FormatExpect(int sequence) => $"expect\t{sequence.ToString(CultureInfo.InvariantCulture)}\n";

    public static string FormatMenu(int sequence, IReadOnlyList<MenuEntry> entries)
    {
        var sb = new StringBuilder("menu\t").Append(sequence.ToString(CultureInfo.InvariantCulture));
        foreach (var entry in entries)
            sb.Append('\t').Append(Code(entry.Kind)).Append(Clean(entry.Text));
        return sb.Append('\n').ToString();
    }

    public static HookMessage? Parse(string line)
    {
        var parts = line.TrimEnd('\r', '\n').Split('\t');
        return parts switch
        {
            ["ready"] => new(HookMessageKind.Ready),
            ["shown", var s] when Number(s, out int seq) => new(HookMessageKind.Shown, seq),
            ["late", var s] when Number(s, out int seq) => new(HookMessageKind.Late, seq),
            ["click", var s, var i] when Number(s, out int seq) && Number(i, out int index) => new(HookMessageKind.Click, seq, index),
            ["error", .. var rest] => new(HookMessageKind.Error, Text: string.Join(' ', rest)),
            _ => null,
        };
    }

    private static bool Number(string s, out int value) =>
        int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    // hook.cpp içindeki RowKind ile aynı olmalı.
    private static char Code(MenuEntryKind kind) => kind switch
    {
        MenuEntryKind.Action => 'b',
        MenuEntryKind.Header => 'h',
        MenuEntryKind.Window => 'w',
        MenuEntryKind.More => 'm',
        MenuEntryKind.All => 'a',
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static string Clean(string text)
    {
        var clean = string.Create(text.Length, text, (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
                span[i] = char.IsControl(source[i]) ? ' ' : source[i];
        });
        if (clean.Length <= MaxText)
            return clean;
        int cut = MaxText - 1;
        if (char.IsHighSurrogate(clean[cut - 1]))
            cut--;
        return clean[..cut] + "…";
    }
}
