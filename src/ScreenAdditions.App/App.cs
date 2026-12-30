using System.Windows.Forms;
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

        Application.EnableVisualStyles();
        // WPF yalnızca yedek görünüm gerekirse yüklenir; bu yüzden ileti döngüsü ona bağlı değildir.
        var ui = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(ui);
        var settings = Settings.Load();
        TrayIcon? tray = null;
        using var coordinator = new MenuCoordinator(settings, new FallbackView(ui), text => ui.Post(_ => tray?.Notify(text), null), title =>
        {
            bool allowed = false;
            ui.Send(_ => allowed = PermissionPrompt.Ask(title), null);
            return allowed;
        });
        using (tray = new TrayIcon(settings, () => coordinator.UsingFallback, coordinator.SetEnabled, coordinator.RetryInMenu,
            () => ElevatedMover.Installed, SetElevatedAllowed, Application.Exit))
        {
            Log.Write($"başladı, Windows {Settings.CurrentBuild}");
            Application.Run();
        }
    }

    private static void SetElevatedAllowed(bool allowed)
    {
        // UAC penceresi beklenirken tepsi menüsü donmasın.
        if (!allowed) Task.Run(ElevatedMover.Uninstall);
        else if (PermissionPrompt.Ask(null)) Task.Run(ElevatedMover.Install);
    }
}
