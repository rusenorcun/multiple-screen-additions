using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using ScreenAdditions.Core;

namespace ScreenAdditions.App.Native;

/// <summary>
/// Yönetici yetkisiyle çalışan pencereleri taşır. Uygulama yükseltilmez; Program Files altındaki küçük yardımcı,
/// kullanıcının bir kez UAC ile onayladığı zamanlanmış görev üzerinden çalıştırılır.
/// </summary>
internal static class ElevatedMover
{
    private const string FolderName = "WindowsScreenAdditions", ExeName = "ScreenAdditions.Mover.exe";
    private static readonly TimeSpan MoveTimeout = TimeSpan.FromSeconds(4);

    private static readonly string Sid = CurrentSid();
    // mover.cpp içindeki TaskName ile aynı olmalı.
    private static readonly string TaskName = $"{FolderName}-{Sid}";
    private static readonly string InstalledExe =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), FolderName, ExeName);

    public static bool Installed => File.Exists(InstalledExe) && FindTask() is not null;

    /// <summary>UAC onayı ister. Kullanıcı reddederse ya da kurulum başarısız olursa false döner.</summary>
    public static bool Install() => RunAsAdministrator("install") && Installed;

    public static bool Uninstall() => RunAsAdministrator("uninstall") && !Installed;

    /// <summary>Pencereleri taşır; hepsi hedef ekrana ulaştıysa true döner.</summary>
    public static bool Move(IReadOnlyList<nint> windows, nint targetMonitor)
    {
        if (Win32.Monitor(targetMonitor) is not { } target || FindTask() is not { } task)
            return false;
        try
        {
            var area = target.WorkArea;
            dynamic run = task.Run($"{area.Left + area.Width / 2} {area.Top + area.Height / 2} {string.Join(',', windows)}");
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed < MoveTimeout && IsRunning(run))
                Thread.Sleep(20);
        }
        catch (COMException e)
        {
            Log.Write($"yönetici yardımcısı çalıştırılamadı: {e.HResult:X8}");
            return false;
        }
        return windows.All(w => Win32.MonitorFromWindow(w, Win32.MONITOR_DEFAULTTONEAREST) == targetMonitor);
    }

    private static bool IsRunning(dynamic run)
    {
        const int TASK_STATE_QUEUED = 2, TASK_STATE_RUNNING = 4;
        try
        {
            run.Refresh();
            return (int)run.State is TASK_STATE_QUEUED or TASK_STATE_RUNNING;
        }
        catch (Exception e) when (e is COMException or FileNotFoundException)
        {
            return false; // Biten görevin çalışma kaydı silinir.
        }
    }

    private static dynamic? FindTask()
    {
        try
        {
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
            service.Connect();
            return service.GetFolder("\\").GetTask(TaskName);
        }
        catch (Exception e) when (e is COMException or FileNotFoundException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool RunAsAdministrator(string mode)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, ExeName), $"{mode} {Sid}")
            {
                UseShellExecute = true, Verb = "runas",
            });
            process!.WaitForExit();
            Log.Write($"yönetici yardımcısı {mode}: {process.ExitCode:X8}");
            return process.ExitCode == 0;
        }
        catch (Win32Exception e)
        {
            Log.Write($"yönetici yardımcısı {mode} başlatılamadı: {e.NativeErrorCode}"); // 1223: kullanıcı reddetti
            return false;
        }
    }

    private static string CurrentSid()
    {
        using var user = WindowsIdentity.GetCurrent();
        return user.User!.Value;
    }
}
