using System.Windows.Forms;

namespace ScreenAdditions.App;

/// <summary>Yönetici pencerelerini taşıma iznini, UAC penceresinden önce ne olacağını anlatarak ister.</summary>
internal static class PermissionPrompt
{
    public static bool Ask(string? windowTitle)
    {
        var allow = new TaskDialogButton("İzin ver") { ShowShieldIcon = true };
        var page = new TaskDialogPage
        {
            Caption = "Windows Screen Additions",
            Heading = "Yönetici pencereleri de taşınsın mı?",
            Text = (windowTitle is null ? "" : $"“{windowTitle}” yönetici yetkisiyle çalıştığı için Windows taşınmasına izin vermiyor.\n\n")
                + "Bir kez onay verirsen Program Files klasörüne yalnızca pencere taşıyan küçük bir yardımcı kurulur ve bir daha sorulmaz. "
                + "İzni sistem tepsisindeki menüden istediğin zaman geri alabilirsin.",
            Icon = TaskDialogIcon.ShieldBlueBar,
            Buttons = { allow, new TaskDialogButton("Şimdi değil") },
            DefaultButton = allow,
        };
        return TaskDialog.ShowDialog(page, TaskDialogStartupLocation.CenterScreen) == allow;
    }
}
