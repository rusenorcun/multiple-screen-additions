using System.Diagnostics;
using System.Windows.Automation;
using ScreenAdditions.App.Native;
using ScreenAdditions.App.Taskbar;
using Xunit.Abstractions;

namespace ScreenAdditions.App.Tests;

public class TaskbarButtonReaderTests(ITestOutputHelper output)
{
    [Theory, InlineData("Shell_TrayWnd"), InlineData("Shell_SecondaryTrayWnd")]
    public void Dugmenin_ustundeki_nokta_uygulamayi_verir(string taskbar)
    {
        var bar = AutomationElement.RootElement.FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.ClassNameProperty, taskbar));
        var buttons = bar.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, "Taskbar.TaskListButtonAutomationPeer"))
            .Cast<AutomationElement>().Select(b => (Id: b.Current.AutomationId, Rect: b.Current.BoundingRectangle)).ToList();
        Assert.NotEmpty(buttons);
        foreach (var (id, rect) in buttons)
        {
            var watch = Stopwatch.StartNew();
            string? found = TaskbarButtonReader.AppIdAt(new() { X = (int)(rect.X + rect.Width / 2), Y = (int)(rect.Y + rect.Height / 2) });
            output.WriteLine($"{watch.ElapsedMilliseconds} ms");
            Assert.Equal(id, $"Appid: {found}");
        }
    }

    [Fact]
    public void Dugme_olmayan_noktada_sonuc_yok()
    {
        var area = WindowCatalog.Monitors()[0].WorkArea;
        Assert.Null(TaskbarButtonReader.AppIdAt(new() { X = area.Left + 5, Y = area.Bottom + 5 }));
    }
}
