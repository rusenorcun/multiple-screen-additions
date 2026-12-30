namespace ScreenAdditions.Core;

public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

/// <summary>Bir ekran; bütün koordinatlar fiziksel pikseldir.</summary>
public sealed record MonitorInfo(nint Handle, PixelRect Bounds, PixelRect WorkArea, double Scale);

public sealed record WindowInfo(nint Handle, string Title, string AppId, nint Monitor);
