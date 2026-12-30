using System.Runtime.InteropServices;

namespace ScreenAdditions.App.Native;

/// <summary>
/// Pencerenin görev çubuğunda gruplandığı uygulama kimliğini verir. Görev çubuğunun kendi kullandığı
/// belgelenmemiş IApplicationResolver'a dayanır; o yoksa yalnızca pencerenin açıkça ilan ettiği kimliği okur.
/// </summary>
internal sealed class AppIdResolver
{
    private readonly IApplicationResolver? _resolver = Create();

    public string? ForWindow(nint hwnd)
    {
        if (_resolver is not null)
        {
            int hr = _resolver.GetAppIDForWindow(hwnd, out nint text, out _, out _, out _);
            string? id = text == 0 ? null : Marshal.PtrToStringUni(text);
            Marshal.FreeCoTaskMem(text);
            if (hr >= 0 && !string.IsNullOrEmpty(id))
                return id;
        }
        return FromWindowProperty(hwnd);
    }

    private static IApplicationResolver? Create()
    {
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("660b90c8-73a9-4b58-8cae-355b7f55341b"));
            return type is null ? null : Activator.CreateInstance(type) as IApplicationResolver;
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            return null;
        }
    }

    private static string? FromWindowProperty(nint hwnd)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) < 0)
            return null;
        var key = new PropertyKey { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
        if (store.GetValue(ref key, out var value) < 0)
            return null;
        try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) : null; }
        finally { PropVariantClear(ref value); }
    }

    [ComImport, Guid("DE25675A-72DE-44b4-9373-05170450C140"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationResolver
    {
        [PreserveSig] int GetAppIDForShortcut(nint item, out nint appId);
        [PreserveSig] int GetAppIDForShortcutObject(nint link, nint item, out nint appId);
        [PreserveSig] int GetAppIDForWindow(nint hwnd, out nint appId, out int pinningPrevented, out int isExplicit, out int embedded);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PropertyKey { public Guid Format; public uint Id; }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public nint Pointer; }

    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(nint hwnd, ref Guid iid, out IPropertyStore store);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
}
