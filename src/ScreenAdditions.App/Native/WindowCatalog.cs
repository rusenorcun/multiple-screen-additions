using ScreenAdditions.Core;

namespace ScreenAdditions.App.Native;

/// <summary>Görev çubuğunda düğmesi olan açık pencereler.</summary>
internal sealed class WindowCatalog(AppIdResolver appIds)
{
    /// <summary>Bu sanal masaüstündeki pencereler, en son kullanılandan eskiye.</summary>
    public IReadOnlyList<WindowInfo> Windows()
    {
        var result = new List<WindowInfo>();
        Win32.EnumWindows((hwnd, _) =>
        {
            if (HasTaskbarButton(hwnd) && Win32.Title(hwnd) is { Length: > 0 } title && appIds.ForWindow(hwnd) is { } appId)
                result.Add(new(hwnd, title, appId, Win32.MonitorFromWindow(hwnd, Win32.MONITOR_DEFAULTTONEAREST)));
            return true;
        }, 0);
        return result;
    }

    public static IReadOnlyList<MonitorInfo> Monitors()
    {
        var result = new List<MonitorInfo>();
        Win32.EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            if (Win32.Monitor(monitor) is { } info)
                result.Add(info);
            return true;
        }, 0);
        return result;
    }

    // Gizlenmiş (cloaked) pencereler diğer sanal masaüstlerinde ya da askıya alınmış uygulamalardadır.
    private static bool HasTaskbarButton(nint hwnd)
    {
        if (!Win32.IsWindowVisible(hwnd) || Win32.IsCloaked(hwnd))
            return false;
        long style = Win32.GetWindowLongPtrW(hwnd, Win32.GWL_EXSTYLE);
        if ((style & Win32.WS_EX_APPWINDOW) != 0)
            return true;
        return (style & (Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE)) == 0 && Win32.GetWindow(hwnd, Win32.GW_OWNER) == 0;
    }
}
