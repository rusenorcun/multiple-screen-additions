using System.Diagnostics;
using ScreenAdditions.App.Native;
using ScreenAdditions.Core;

namespace ScreenAdditions.App.Taskbar;

/// <summary>Windows'un açık sağ tık menüsünün penceresini bulur.</summary>
internal static class JumpListLocator
{
    public const string HostProcess = "ShellExperienceHost";

    private static volatile int _lastHost;

    /// <summary>Bu oturumdaki menü sürecinin kimliği; çalışmıyorsa null.</summary>
    public static int? HostProcessId()
    {
        // Bütün süreçleri taramak pahalıdır ve menü açıkken art arda sorulur; bilinen sürecin hâlâ o olduğuna bakmak yeter.
        int last = _lastHost;
        if (last != 0 && Win32.ProcessName(last) == HostProcess)
            return last;
        int? found = Scan();
        _lastHost = found ?? 0;
        return found;
    }

    private static int? Scan()
    {
        using var self = Process.GetCurrentProcess();
        int? found = null;
        foreach (var process in Process.GetProcessesByName(HostProcess))
        {
            using (process)
                if (process.SessionId == self.SessionId)
                    found = process.Id;
        }
        return found;
    }

    /// <summary>Tıklanan noktanın hizasında açık menünün çerçevesi (gölge payı dahil).</summary>
    public static PixelRect? Find(Win32.POINT click)
    {
        if (HostProcessId() is not { } host)
            return null;
        nint hwnd = 0;
        while ((hwnd = Win32.FindWindowExW(0, hwnd, "Windows.UI.Core.CoreWindow", null)) != 0)
        {
            Win32.GetWindowThreadProcessId(hwnd, out uint owner);
            if (owner != host || !Win32.IsWindowVisible(hwnd) || Win32.IsCloaked(hwnd))
                continue;
            // Aynı süreç bildirimleri de çizer; onlar tıklanan düğmenin hizasında değildir.
            var rect = Win32.WindowRect(hwnd);
            if (rect.Height > 1 && rect.Left <= click.X && click.X <= rect.Right)
                return rect;
        }
        return null;
    }
}
