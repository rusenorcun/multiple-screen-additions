using System.IO;

namespace ScreenAdditions.App;

/// <summary>Sorun giderme günlüğü. Pencere adları gibi kişisel içerik yazılmaz.</summary>
internal static class Log
{
    private const long MaxBytes = 256 * 1024;
    private static readonly Lock Gate = new();
    private static readonly string FilePath = Path.Combine(Settings.Folder, "app.log");

    public static void Write(string message)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > MaxBytes)
                    File.Delete(FilePath);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
