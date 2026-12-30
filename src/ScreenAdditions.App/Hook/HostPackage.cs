using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ScreenAdditions.App.Taskbar;

namespace ScreenAdditions.App.Hook;

/// <summary>Menü sürecinin Windows tarafından askıya alınma durumunu yönetir.</summary>
internal static class HostPackage
{
    /// <summary>Askıdaki menü sürecini çalıştırır; işi bitince Windows onu kendisi yeniden askıya alır.</summary>
    public static void Wake()
    {
        try
        {
            if (JumpListLocator.HostProcessId() is not { } pid || FullName(pid) is not { } name)
                return;
            var type = Type.GetTypeFromCLSID(new Guid("B1AEC16F-2383-4852-B0E9-8F0B1DC66B4D"), throwOnError: true)!;
            int hr = ((IPackageDebugSettings)Activator.CreateInstance(type)!).Resume(name);
            if (hr < 0)
                Log.Write($"menü süreci uyandırılamadı: {hr:X8}");
        }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException or InvalidOperationException)
        {
            Log.Write($"menü süreci uyandırılamadı: {e.GetType().Name}");
        }
    }

    private static string? FullName(int pid)
    {
        using var process = Process.GetProcessById(pid);
        int length = 256;
        var name = new StringBuilder(length);
        return GetPackageFullName(process.Handle, ref length, name) == 0 ? name.ToString() : null;
    }

    [ComImport, Guid("F27C3930-8029-4AD1-94E3-3DBA417810C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPackageDebugSettings
    {
        [PreserveSig] int EnableDebugging([MarshalAs(UnmanagedType.LPWStr)] string package, [MarshalAs(UnmanagedType.LPWStr)] string? debugger, nint environment);
        [PreserveSig] int DisableDebugging([MarshalAs(UnmanagedType.LPWStr)] string package);
        [PreserveSig] int Suspend([MarshalAs(UnmanagedType.LPWStr)] string package);
        [PreserveSig] int Resume([MarshalAs(UnmanagedType.LPWStr)] string package);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetPackageFullName(nint process, ref int length, StringBuilder name);
}
