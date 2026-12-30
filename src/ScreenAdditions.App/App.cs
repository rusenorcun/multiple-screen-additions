using System.Windows;
using ScreenAdditions.App.Native;

namespace ScreenAdditions.App;

internal static class App
{
    [STAThread]
    private static void Main()
    {
        using var single = new Mutex(true, @"Local\WindowsScreenAdditions", out bool first);
        if (!first)
            return;

        System.Windows.Forms.Application.EnableVisualStyles();
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var settings = Settings.Load();
        TrayIcon? tray = null;
        using var coordinator = new MenuCoordinator(settings, new FallbackView(app.Dispatcher),
            text => app.Dispatcher.BeginInvoke(() => tray?.Notify(text)),
            title => app.Dispatcher.Invoke(() => PermissionPrompt.Ask(title)));
        using (tray = new TrayIcon(settings, () => coordinator.UsingFallback, coordinator.SetEnabled, coordinator.RetryInMenu,
            () => ElevatedMover.Installed, SetElevatedAllowed, app.Shutdown))
        {
            Log.Write($"başladı, Windows {Settings.CurrentBuild}");
            app.Run();
        }
    }

    private static void SetElevatedAllowed(bool allowed)
    {
        // UAC penceresi beklenirken tepsi menüsü donmasın.
        if (!allowed) Task.Run(ElevatedMover.Uninstall);
        else if (PermissionPrompt.Ask(null)) Task.Run(ElevatedMover.Install);
    }
}
