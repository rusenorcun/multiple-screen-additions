namespace ScreenAdditions.Core;

public static class PlacementCalculator
{
    /// <summary>Pencerenin görünen çerçevesini kaynak ekrandan hedef ekrandaki karşılığına taşır.</summary>
    public static PixelRect Map(PixelRect window, MonitorInfo from, MonitorInfo to, bool resizable)
    {
        if (window == from.Bounds)
            return to.Bounds;

        var source = from.WorkArea;
        var target = to.WorkArea;
        double scaleX = (double)target.Width / source.Width;
        double scaleY = (double)target.Height / source.Height;

        int width, height;
        if (resizable)
        {
            width = Math.Min(Round(window.Width * scaleX), target.Width);
            height = Math.Min(Round(window.Height * scaleY), target.Height);
        }
        else
        {
            width = Round(window.Width * to.Scale / from.Scale);
            height = Round(window.Height * to.Scale / from.Scale);
        }

        int left = Fit(target.Left + Round((window.Left - source.Left) * scaleX), width, target.Left, target.Right);
        int top = Fit(target.Top + Round((window.Top - source.Top) * scaleY), height, target.Top, target.Bottom);
        return new PixelRect(left, top, left + width, top + height);
    }

    // Sığmayan pencerede başlangıç kenarı önceliklidir; başlık çubuğu hep erişilebilir kalır.
    private static int Fit(int start, int length, int min, int max) => Math.Max(min, Math.Min(start, max - length));

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
