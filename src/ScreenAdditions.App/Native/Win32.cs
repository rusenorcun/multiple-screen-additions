using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using ScreenAdditions.Core;

namespace ScreenAdditions.App.Native;

internal static class Win32
{
    public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    public const long WS_THICKFRAME = 0x00040000, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000;
    public const uint GW_OWNER = 4, GA_ROOT = 2;
    public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10;
    public const int SW_MAXIMIZE = 3, SW_SHOWNOACTIVATE = 4, SW_RESTORE = 9;
    public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAKED = 14;
    public const uint MONITOR_DEFAULTTONEAREST = 2;
    public const int ERROR_ACCESS_DENIED = 5;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public readonly PixelRect ToPixelRect() => new(Left, Top, Right, Bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }

    public delegate bool EnumWindowsProc(nint hwnd, nint param);
    public delegate bool EnumMonitorsProc(nint monitor, nint dc, nint rect, nint param);

    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, nint param);
    [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(nint dc, nint clip, EnumMonitorsProc callback, nint param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfoW(nint monitor, ref MONITORINFO info);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] public static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll")] public static extern nint MonitorFromPoint(POINT point, uint flags);
    [DllImport("user32.dll")] public static extern nint WindowFromPoint(POINT point);
    [DllImport("user32.dll")] public static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("user32.dll")] public static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("user32.dll")] public static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] public static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll", SetLastError = true)] public static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint hwnd, out RECT rect);
    [DllImport("user32.dll")] public static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32.dll")] public static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(nint hwnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [DllImport("user32.dll", SetLastError = true)] public static extern nint SendMessageTimeoutW(nint hwnd, uint message, nint w, nint l, uint flags, uint timeout, out nint result);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out RECT value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);

    /// <summary>Esc tuşuna basıp bırakır.</summary>
    public static void PressEscape()
    {
        const ushort VK_ESCAPE = 0x1B;
        const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 2;
        INPUT[] inputs = [new() { Type = INPUT_KEYBOARD, Key = VK_ESCAPE }, new() { Type = INPUT_KEYBOARD, Key = VK_ESCAPE, Flags = KEYEVENTF_KEYUP }];
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    // x64 yerleşimi; yalnızca klavye alanları tanımlı.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct INPUT
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(12)] public uint Flags;
    }

    [DllImport("user32.dll")] private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [DllImport("user32.dll")] public static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll")] public static extern uint GetPixel(nint dc, int x, int y);

    /// <summary>Çalışan sürecin uzantısız dosya adı; süreç kapandıysa null.</summary>
    public static unsafe string? ProcessName(int pid)
    {
        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000, STILL_ACTIVE = 259;
        nint process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process == 0)
            return null;
        try
        {
            const int Capacity = 1024;
            char* path = stackalloc char[Capacity];
            int length = Capacity;
            // Kapanmış süreç, tanıtıcısı başka yerde açık kaldığı sürece sorgulanabilir.
            return GetExitCodeProcess(process, out uint exit) && exit == STILL_ACTIVE && QueryFullProcessImageNameW(process, 0, path, ref length)
                ? Path.GetFileNameWithoutExtension(new ReadOnlySpan<char>(path, length)).ToString()
                : null;
        }
        finally { CloseHandle(process); }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern nint FindWindowExW(nint parent, nint after, string className, string? title);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(nint process, out uint code);
    [DllImport("kernel32.dll")] private static extern unsafe bool QueryFullProcessImageNameW(nint process, uint flags, char* path, ref int length);

    public static string ClassName(nint hwnd)
    {
        var sb = new StringBuilder(256);
        GetClassNameW(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public static string Title(nint hwnd)
    {
        var sb = new StringBuilder(512);
        GetWindowTextW(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public static bool IsCloaked(nint hwnd) =>
        DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0;

    public static PixelRect WindowRect(nint hwnd) => GetWindowRect(hwnd, out var r) ? r.ToPixelRect() : default;

    /// <summary>Görünmez yeniden boyutlandırma kenarları hariç, ekranda görünen çerçeve.</summary>
    public static PixelRect VisibleRect(nint hwnd) =>
        DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT r, Marshal.SizeOf<RECT>()) == 0
            ? r.ToPixelRect() : WindowRect(hwnd);

    public static MonitorInfo? Monitor(nint monitor)
    {
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfoW(monitor, ref info))
            return null;
        double scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        return new(monitor, info.Monitor.ToPixelRect(), info.Work.ToPixelRect(), scale);
    }
}
