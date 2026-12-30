using System.Runtime.InteropServices;
using ScreenAdditions.App.Native;

namespace ScreenAdditions.App.Taskbar;

/// <summary>Görev çubuğuna yapılan sağ tıklamaları, menü açılmadan önce (tuş basılırken) bildirir.</summary>
internal sealed class RightClickWatcher : IDisposable
{
    private const int WH_MOUSE_LL = 14, WM_RBUTTONDOWN = 0x204, WM_QUIT = 0x12;

    private readonly Action<Win32.POINT> _clicked;
    private readonly HookProc _callback; // Alan olarak tutulur; yoksa çöp toplayıcı işlevi siler.
    private readonly Thread _thread;
    private uint _threadId;

    /// <param name="clicked">Fare kancasında çağrılır; hemen dönmelidir.</param>
    public RightClickWatcher(Action<Win32.POINT> clicked)
    {
        _clicked = clicked;
        _callback = OnMouse;
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Sağ tık kancası", Priority = ThreadPriority.Highest };
        _thread.Start();
        ready.Wait();
    }

    public void Dispose()
    {
        PostThreadMessageW(_threadId, WM_QUIT, 0, 0);
        _thread.Join(1000);
    }

    private void Run(ManualResetEventSlim ready)
    {
        _threadId = GetCurrentThreadId();
        nint hook = SetWindowsHookExW(WH_MOUSE_LL, _callback, GetModuleHandleW(null), 0);
        if (hook == 0)
            Log.Write($"fare kancası kurulamadı: {Marshal.GetLastWin32Error()}");
        ready.Set();
        while (GetMessageW(out _, 0, 0, 0) > 0) { }
        UnhookWindowsHookEx(hook);
    }

    private nint OnMouse(int code, nint message, nint data)
    {
        if (code >= 0 && message == WM_RBUTTONDOWN)
        {
            var point = Marshal.PtrToStructure<Win32.POINT>(data);
            if (Win32.ClassName(Win32.GetAncestor(Win32.WindowFromPoint(point), Win32.GA_ROOT)) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
                _clicked(point);
        }
        return CallNextHookEx(0, code, message, data);
    }

    private delegate nint HookProc(int code, nint message, nint data);

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public nint Hwnd; public uint Message; public nint W, L; public uint Time; public Win32.POINT Point; }

    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookExW(int id, HookProc proc, nint module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint w, nint l);
    [DllImport("user32.dll")] private static extern int GetMessageW(out MSG message, nint hwnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PostThreadMessageW(uint thread, uint message, nint w, nint l);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
}
