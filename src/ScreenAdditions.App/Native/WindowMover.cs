using System.Runtime.InteropServices;
using ScreenAdditions.Core;

namespace ScreenAdditions.App.Native;

internal enum MoveResult { Moved, AccessDenied, NotResponding, Gone }

internal static class WindowMover
{
    private const uint ResponseTimeoutMs = 1000;

    /// <summary>Pencereyi durumunu koruyarak hedef ekrana taşır. Bekletebilir; arayüz iş parçacığında çağrılmamalı.</summary>
    public static MoveResult Move(nint hwnd, nint targetMonitor)
    {
        if (!Win32.IsWindow(hwnd))
            return MoveResult.Gone;
        if (!Responds(hwnd))
            return MoveResult.NotResponding;
        if (Win32.Monitor(Win32.MonitorFromWindow(hwnd, Win32.MONITOR_DEFAULTTONEAREST)) is not { } from
            || Win32.Monitor(targetMonitor) is not { } to)
            return MoveResult.Gone;

        // Yetki yoksa ShowWindow sessizce başarısız olur; durumu bozmadan önce sınanır.
        if (!Win32.SetWindowPos(hwnd, 0, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE))
            return Marshal.GetLastWin32Error() == Win32.ERROR_ACCESS_DENIED ? MoveResult.AccessDenied : MoveResult.Gone;

        if (Win32.IsIconic(hwnd))
            Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
        bool maximized = Win32.IsZoomed(hwnd);
        if (maximized)
            Win32.ShowWindow(hwnd, Win32.SW_SHOWNOACTIVATE);

        bool resizable = (Win32.GetWindowLongPtrW(hwnd, Win32.GWL_STYLE) & Win32.WS_THICKFRAME) != 0;
        var desired = PlacementCalculator.Map(Win32.VisibleRect(hwnd), from, to, resizable);

        // İlk taşımada ölçek değişirse uygulama kendini yeniden boyutlandırabilir; ikincisi kesin yeri verir.
        Place(hwnd, desired, resizable);
        Place(hwnd, desired, resizable);
        if (desired != to.Bounds)
            KeepInside(hwnd, to.WorkArea);

        if (maximized)
            Win32.ShowWindow(hwnd, Win32.SW_MAXIMIZE);
        return Win32.MonitorFromWindow(hwnd, Win32.MONITOR_DEFAULTTONEAREST) == targetMonitor ? MoveResult.Moved : MoveResult.Gone;
    }

    private static bool Responds(nint hwnd)
    {
        const uint WM_NULL = 0, SMTO_ABORTIFHUNG = 2;
        return Win32.SendMessageTimeoutW(hwnd, WM_NULL, 0, 0, SMTO_ABORTIFHUNG, ResponseTimeoutMs, out _) != 0
            || Marshal.GetLastWin32Error() == Win32.ERROR_ACCESS_DENIED;
    }

    private static void Place(nint hwnd, PixelRect visible, bool resizable)
    {
        var outer = Win32.WindowRect(hwnd);
        var inner = Win32.VisibleRect(hwnd);
        int left = visible.Left - (inner.Left - outer.Left);
        int top = visible.Top - (inner.Top - outer.Top);
        int width = visible.Width + outer.Width - inner.Width;
        int height = visible.Height + outer.Height - inner.Height;
        Win32.SetWindowPos(hwnd, 0, left, top, width, height,
            Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | (resizable ? 0 : Win32.SWP_NOSIZE));
    }

    // En küçük boyutu olan pencereler istenenden büyük kalabilir.
    private static void KeepInside(nint hwnd, PixelRect area)
    {
        var visible = Win32.VisibleRect(hwnd);
        int dx = Math.Max(area.Left, Math.Min(visible.Left, area.Right - visible.Width)) - visible.Left;
        int dy = Math.Max(area.Top, Math.Min(visible.Top, area.Bottom - visible.Height)) - visible.Top;
        if (dx == 0 && dy == 0)
            return;
        var outer = Win32.WindowRect(hwnd);
        Win32.SetWindowPos(hwnd, 0, outer.Left + dx, outer.Top + dy, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
    }
}
