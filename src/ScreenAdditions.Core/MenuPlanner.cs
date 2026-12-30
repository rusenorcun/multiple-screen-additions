namespace ScreenAdditions.Core;

public enum MenuEntryKind { Action, Header, Window, More, All }

/// <summary>Menüde gösterilecek bir satır. <see cref="Windows"/> boşsa satır tıklanamaz.</summary>
public sealed record MenuEntry(MenuEntryKind Kind, string Text, IReadOnlyList<nint> Windows);

public static class MenuPlanner
{
    public const int MaxListedWindows = 8;
    private const string BringHere = "Bu ekrana getir";
    private const string BringAll = "Tümünü getir";

    public static IReadOnlyList<MenuEntry> Build(IEnumerable<WindowInfo> byRecency, string appId, nint target)
    {
        var elsewhere = byRecency
            .Where(w => w.Monitor != target && string.Equals(w.AppId, appId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (elsewhere.Count == 0)
            return [];
        if (elsewhere.Count == 1)
            return [new(MenuEntryKind.Action, BringHere, [elsewhere[0].Handle])];

        var entries = new List<MenuEntry> { new(MenuEntryKind.Header, BringHere, []) };
        entries.AddRange(elsewhere.Take(MaxListedWindows).Select(w => new MenuEntry(MenuEntryKind.Window, w.Title, [w.Handle])));
        if (elsewhere.Count > MaxListedWindows)
            entries.Add(new(MenuEntryKind.More, $"+{elsewhere.Count - MaxListedWindows} pencere daha", []));
        entries.Add(new(MenuEntryKind.All, BringAll, [.. elsewhere.Select(w => w.Handle)]));
        return entries;
    }
}
