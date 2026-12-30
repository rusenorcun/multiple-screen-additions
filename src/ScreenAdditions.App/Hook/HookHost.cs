using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using ScreenAdditions.App.Taskbar;
using ScreenAdditions.Core;

namespace ScreenAdditions.App.Hook;

/// <summary>ShellHook modülünü menü sürecine yükler ve onunla kanal üzerinden konuşur.</summary>
internal sealed class HookHost : IDisposable
{
    // hook.cpp içindeki ClsidHook ile aynı olmalı.
    private static readonly Guid HookClsid = new("5d0f7c1a-3b52-4e0e-9a7e-610c2f4b8d13");
    private const string HostPackage = "Microsoft.Windows.ShellExperienceHost_cw5n1h2txyewy";
    private const int ErrorNotFound = unchecked((int)0x80070490);
    private static readonly TimeSpan AttachTimeout = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan SuspiciousLifetime = TimeSpan.FromSeconds(60);

    private readonly string _dll = Path.Combine(AppContext.BaseDirectory, "ScreenAdditions.ShellHook.dll");
    private readonly SemaphoreSlim _attach = new(1, 1), _write = new(1, 1);
    private volatile NamedPipeServerStream? _pipe;

    public event Action<HookMessage>? Message;

    /// <summary>Bağlantı koptu. Değer, menü sürecinin bağlandıktan kısa süre sonra kapandığını belirtir.</summary>
    public event Action<bool>? Disconnected;

    public bool Connected => _pipe is { IsConnected: true };

    /// <summary>
    /// Menü süreci boştayken askıda olduğundan bağlanma ancak menü açılırken başarılı olur; bu yüzden kısa süre yeniden denenir.
    /// </summary>
    public async Task<bool> TryAttachAsync()
    {
        await _attach.WaitAsync();
        try
        {
            if (Connected)
                return true;
            if (!EnsureReadable())
                return false;

            string name = $"WindowsScreenAdditions.{Guid.NewGuid():N}";
            var pipe = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 4096, 16384, Security());
            try
            {
                int? pid = await InjectAsync(name);
                if (pid is null)
                    return Fail(pipe);
                using var timeout = new CancellationTokenSource(AttachTimeout);
                await pipe.WaitForConnectionAsync(timeout.Token);
                if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out uint client) || client != pid)
                {
                    Log.Write("kanala beklenmeyen süreç bağlandı");
                    return Fail(pipe);
                }
                _pipe = pipe;
                Log.Write("menü sürecine bağlanıldı");
                _ = ReadAsync(pipe, pid.Value);
                return true;
            }
            catch (OperationCanceledException)
            {
                return Fail(pipe);
            }
        }
        finally { _attach.Release(); }
    }

    public async Task SendAsync(string line)
    {
        if (_pipe is not { } pipe)
            return;
        await _write.WaitAsync();
        try
        {
            using var timeout = new CancellationTokenSource(1000);
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(line), timeout.Token);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException or InvalidOperationException)
        {
            pipe.Dispose();
        }
        finally { _write.Release(); }
    }

    /// <summary>Kanalı kapatır; modül menüye eklediklerini kaldırır.</summary>
    public void Detach() => Interlocked.Exchange(ref _pipe, null)?.Dispose();

    public void Dispose() => Detach();

    private static bool Fail(NamedPipeServerStream pipe)
    {
        pipe.Dispose();
        return false;
    }

    private async Task<int?> InjectAsync(string pipeName)
    {
        var watch = Stopwatch.StartNew();
        int result = ErrorNotFound;
        while (watch.Elapsed < AttachTimeout)
        {
            if (JumpListLocator.HostProcessId() is { } pid)
            {
                // Bir bağlantı adı başka bir araç tarafından kullanılıyor olabilir.
                for (int i = 1; i <= 4; i++)
                {
                    result = InitializeXamlDiagnosticsEx($"VisualDiagConnection{i}", (uint)pid, null, _dll, HookClsid, pipeName);
                    if (result >= 0)
                        return pid;
                    if (result != ErrorNotFound)
                        break;
                }
            }
            await Task.Delay(30);
        }
        Log.Write($"menü sürecine bağlanılamadı: {result:X8}");
        return null;
    }

    private async Task ReadAsync(NamedPipeServerStream pipe, int pid)
    {
        long attached = Stopwatch.GetTimestamp();
        try
        {
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 1024, leaveOpen: true);
            while (await reader.ReadLineAsync() is { } line)
                if (MenuProtocol.Parse(line) is { } message)
                    Message?.Invoke(message);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException) { }

        bool detachedByUs = Interlocked.CompareExchange(ref _pipe, null, pipe) != pipe;
        pipe.Dispose();
        if (detachedByUs)
            return;
        bool crashed = Stopwatch.GetElapsedTime(attached) < SuspiciousLifetime && await ExitedAsync(pid);
        Log.Write($"menü süreciyle bağlantı koptu, çökme şüphesi: {crashed}");
        Disconnected?.Invoke(crashed);
    }

    private static async Task<bool> ExitedAsync(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            using var timeout = new CancellationTokenSource(1000);
            await process.WaitForExitAsync(timeout.Token);
            return true;
        }
        catch (ArgumentException) { return true; }
        catch (OperationCanceledException) { return false; }
    }

    // Menü süreci bir uygulama kapsayıcısında çalışır ve yalnızca paketlere açık dosyaları yükleyebilir.
    private bool EnsureReadable()
    {
        try
        {
            var file = new FileInfo(_dll);
            var security = file.GetAccessControl();
            foreach (var sid in new[] { "S-1-15-2-1", "S-1-15-2-2" })
                security.AddAccessRule(new(new SecurityIdentifier(sid), FileSystemRights.ReadAndExecute, AccessControlType.Allow));
            file.SetAccessControl(security);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"ShellHook dosyası hazırlanamadı: {e.GetType().Name}");
            return false;
        }
    }

    private static PipeSecurity Security()
    {
        var security = new PipeSecurity();
        using var user = WindowsIdentity.GetCurrent();
        security.AddAccessRule(new(user.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        Marshal.ThrowExceptionForHR(DeriveAppContainerSidFromAppContainerName(HostPackage, out nint sid));
        try
        {
            security.AddAccessRule(new(new SecurityIdentifier(sid), PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize, AccessControlType.Allow));
        }
        finally { FreeSid(sid); }
        return security;
    }

    [DllImport("Windows.UI.Xaml.dll", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int InitializeXamlDiagnosticsEx(string endpoint, uint pid, string? diagnosticsDll, string tapDll, Guid clsid, string data);
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] private static extern int DeriveAppContainerSidFromAppContainerName(string name, out nint sid);
    [DllImport("advapi32.dll")] private static extern nint FreeSid(nint sid);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetNamedPipeClientProcessId(nint pipe, out uint pid);
}
