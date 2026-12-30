using System.Drawing;
using System.Windows.Forms;

namespace ScreenAdditions.App.Tests;

/// <summary>Kendi iş parçacığında çalışan gerçek bir pencere.</summary>
internal sealed class TestWindow : IDisposable
{
    private readonly Form _form;
    private readonly Thread _thread;

    public nint Handle { get; }

    public TestWindow(Rectangle bounds, bool resizable = true)
    {
        var ready = new TaskCompletionSource<(Form, nint)>();
        _thread = new Thread(() =>
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            var form = new Form
            {
                Text = "ScreenAdditions test penceresi", StartPosition = FormStartPosition.Manual, Bounds = bounds,
                FormBorderStyle = resizable ? FormBorderStyle.Sizable : FormBorderStyle.FixedSingle,
            };
            form.Shown += (_, _) => ready.SetResult((form, form.Handle));
            Application.Run(form);
        });
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.IsBackground = true;
        _thread.Start();
        (_form, Handle) = ready.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
    }

    public void Do(Action<Form> action) => _form.Invoke(() => action(_form));

    public void Hang(TimeSpan time) => _form.BeginInvoke(() => Thread.Sleep(time));

    public void Dispose()
    {
        _form.BeginInvoke(_form.Close);
        _thread.Join(TimeSpan.FromSeconds(8));
    }
}
