using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Automation;
using System.Windows.Forms;
using ScreenAdditions.App.Native;
using ScreenAdditions.Core;
using Xunit.Abstractions;

namespace ScreenAdditions.App.Tests;

/// <summary>Bu testler gerçek masaüstünde çalışır ve en az iki ekran ister.</summary>
public class WindowTests(ITestOutputHelper output)
{
    private static readonly IReadOnlyList<MonitorInfo> Monitors = WindowCatalog.Monitors();

    private static (MonitorInfo From, MonitorInfo To) Pair(bool reverse)
    {
        Assert.True(Monitors.Count >= 2, "Bu test iki ekran ister.");
        return reverse ? (Monitors[1], Monitors[0]) : (Monitors[0], Monitors[1]);
    }

    private static Rectangle Inside(MonitorInfo m) => new(m.WorkArea.Left + 200, m.WorkArea.Top + 150, 900, 600);

    /// <summary>Uygulamanın kendi taşıyıcısı ya da yönetici pencereleri için kullanılan yardımcı program.</summary>
    private static bool Move(bool helper, nint window, MonitorInfo to)
    {
        if (!helper)
            return WindowMover.Move(window, to.Handle) == MoveResult.Moved;
        using var process = Process.Start(Path.Combine(AppContext.BaseDirectory, "ScreenAdditions.Mover.exe"),
            ["move", $"{to.WorkArea.Left + 10}", $"{to.WorkArea.Top + 10}", $"{window}"]);
        Assert.True(process.WaitForExit(5000));
        return process.ExitCode == 0;
    }

    private static nint MonitorOf(nint hwnd) => Win32.MonitorFromWindow(hwnd, Win32.MONITOR_DEFAULTTONEAREST);

    [Fact]
    public void Kimlikler_gorev_cubugundakilerle_ayni()
    {
        var bar = AutomationElement.RootElement.FindFirst(TreeScope.Children,
            new PropertyCondition(AutomationElement.ClassNameProperty, "Shell_TrayWnd"));
        var buttons = bar.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ClassNameProperty, "Taskbar.TaskListButtonAutomationPeer"))
            .Cast<AutomationElement>().Select(b => b.Current.AutomationId.Replace("Appid: ", ""))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var watch = Stopwatch.StartNew();
        var windows = new WindowCatalog(new AppIdResolver()).Windows();
        output.WriteLine($"{windows.Count} pencere, {watch.ElapsedMilliseconds} ms");
        foreach (var w in windows)
            output.WriteLine($"{(buttons.Contains(w.AppId) ? "var" : "YOK")} {w.AppId}");
        Assert.NotEmpty(windows);
        Assert.All(windows, w => Assert.Contains(w.AppId, buttons));
    }

    [Theory, InlineData(false, false), InlineData(true, false), InlineData(false, true), InlineData(true, true)]
    public void Normal_pencere_goreli_yerini_korur(bool reverse, bool helper)
    {
        var (from, to) = Pair(reverse);
        using var window = new TestWindow(Inside(from));
        var expected = PlacementCalculator.Map(Win32.VisibleRect(window.Handle), from, to, true);
        Assert.True(Move(helper, window.Handle, to));
        Assert.Equal(expected, Win32.VisibleRect(window.Handle));
    }

    [Theory, InlineData(false, false), InlineData(true, false), InlineData(false, true), InlineData(true, true)]
    public void Kaplayan_pencere_yine_kaplar_ve_geri_alininca_hedefte_kalir(bool reverse, bool helper)
    {
        var (from, to) = Pair(reverse);
        using var window = new TestWindow(Inside(from));
        window.Do(f => f.WindowState = FormWindowState.Maximized);
        Assert.True(Move(helper, window.Handle, to));
        Assert.True(Win32.IsZoomed(window.Handle));
        Assert.Equal(to.Handle, MonitorOf(window.Handle));
        window.Do(f => f.WindowState = FormWindowState.Normal);
        Assert.Equal(to.Handle, MonitorOf(window.Handle));
    }

    [Theory, InlineData(FormWindowState.Normal, false), InlineData(FormWindowState.Maximized, false)]
    [InlineData(FormWindowState.Normal, true), InlineData(FormWindowState.Maximized, true)]
    public void Simge_durumundaki_pencere_onceki_haliyle_acilir(FormWindowState before, bool helper)
    {
        var (from, to) = Pair(false);
        using var window = new TestWindow(Inside(from));
        window.Do(f => f.WindowState = before);
        window.Do(f => f.WindowState = FormWindowState.Minimized);
        Assert.Equal(from.Handle, MonitorOf(window.Handle));
        Assert.True(Move(helper, window.Handle, to));
        Assert.False(Win32.IsIconic(window.Handle));
        Assert.Equal(before == FormWindowState.Maximized, Win32.IsZoomed(window.Handle));
        Assert.Equal(to.Handle, MonitorOf(window.Handle));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void Sabit_boyutlu_pencere_boyutunu_korur(bool helper)
    {
        var (from, to) = Pair(false);
        using var window = new TestWindow(Inside(from), resizable: false);
        var before = Win32.VisibleRect(window.Handle);
        Assert.True(Move(helper, window.Handle, to));
        var after = Win32.VisibleRect(window.Handle);
        Assert.Equal((before.Width * to.Scale / from.Scale, before.Height * to.Scale / from.Scale), (after.Width, after.Height));
    }

    [Fact]
    public void Yanit_vermeyen_pencere_bekletmez()
    {
        var (from, to) = Pair(false);
        using var window = new TestWindow(Inside(from));
        window.Hang(TimeSpan.FromSeconds(4));
        Thread.Sleep(100);
        var watch = Stopwatch.StartNew();
        Assert.Equal(MoveResult.NotResponding, WindowMover.Move(window.Handle, to.Handle));
        Assert.True(watch.ElapsedMilliseconds < 2000, $"{watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void Kapanmis_pencere_bildirilir() => Assert.Equal(MoveResult.Gone, WindowMover.Move(0x7ffffff0, Monitors[0].Handle));
}
