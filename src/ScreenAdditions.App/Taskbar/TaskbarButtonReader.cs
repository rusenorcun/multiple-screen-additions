using System.Windows.Automation;
using ScreenAdditions.App.Native;

namespace ScreenAdditions.App.Taskbar;

internal static class TaskbarButtonReader
{
    private const string Prefix = "Appid: ";

    private static readonly Condition Buttons = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
    private static readonly CacheRequest ButtonProperties = CreateCache();

    /// <summary>Noktadaki görev çubuğu düğmesinin uygulama kimliği; düğme yoksa null.</summary>
    public static string? AppIdAt(Win32.POINT point)
    {
        try
        {
            // Noktadan arama (FromPoint) düğmeyi değil görev çubuğunun tamamını verdiği için düğmeler konumlarıyla karşılaştırılır.
            nint taskbar = Win32.GetAncestor(Win32.WindowFromPoint(point), Win32.GA_ROOT);
            if (taskbar == 0)
                return null;
            // Düğmeleri çizen alt pencerede aramak, görev çubuğunun tamamını dolaşmaktan belirgin biçimde hızlıdır.
            nint content = Win32.FindWindowExW(taskbar, 0, "Windows.UI.Composition.DesktopWindowContentBridge", null);
            if (content != 0 && TryFind(content, point, out var appId))
                return appId;
            TryFind(taskbar, point, out appId);
            return appId;
        }
        catch (Exception e) when (e is ElementNotAvailableException or System.Runtime.InteropServices.COMException or TimeoutException)
        {
            Log.Write($"görev çubuğu düğmesi okunamadı: {e.GetType().Name}");
        }
        return null;
    }

    /// <returns>Pencerede hiç uygulama düğmesi yoksa false; o zaman başka yerde aranmalıdır.</returns>
    private static bool TryFind(nint window, Win32.POINT point, out string? appId)
    {
        appId = null;
        bool any = false;
        var root = AutomationElement.FromHandle(window);
        using (ButtonProperties.Activate())
        {
            foreach (AutomationElement button in root.FindAll(TreeScope.Descendants, Buttons))
            {
                if (button.Cached.AutomationId is not { } id || !id.StartsWith(Prefix, StringComparison.Ordinal))
                    continue;
                any = true;
                if (!button.Cached.BoundingRectangle.Contains(point.X, point.Y))
                    continue;
                appId = id[Prefix.Length..];
                return true;
            }
        }
        return any;
    }

    /// <summary>Erişilebilirlik altyapısının yavaş ilk yüklemesini tıklamadan önce yapar.</summary>
    public static void WarmUp()
    {
        if (WindowCatalog.Monitors() is [var monitor, ..])
            AppIdAt(new() { X = monitor.Bounds.Left + 1, Y = monitor.Bounds.Bottom - 1 });
    }

    private static CacheRequest CreateCache()
    {
        var cache = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
        cache.Add(AutomationElement.AutomationIdProperty);
        cache.Add(AutomationElement.BoundingRectangleProperty);
        return cache;
    }
}
