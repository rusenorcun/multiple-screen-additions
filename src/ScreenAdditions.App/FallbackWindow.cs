using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using ScreenAdditions.App.Native;
using ScreenAdditions.App.Taskbar;
using ScreenAdditions.Core;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;

namespace ScreenAdditions.App;

/// <summary>
/// Windows menüsünün üst kenarına bitişen ve onun devamı gibi görünen pencere. Alt kenarı menünün arkasına girer;
/// menü her zaman bu pencerenin üstünde çizildiği için yuvarlak köşelerinin çevresi de aynı renkle dolar.
/// </summary>
internal sealed class FallbackView(SynchronizationContext ui) : IFallbackView
{
    private volatile bool _used;
    private FallbackWindow? _window;

    public void Show(IReadOnlyList<MenuEntry> entries, PixelRect menu, Win32.POINT click, Action<int> chosen)
    {
        _used = true;
        ui.Post(_ =>
        {
            _window?.Close();
            _window = new FallbackWindow(entries, menu, click, chosen);
            _window.Show();
        }, null);
    }

    public void Close()
    {
        // Her tıklamada çağrılır; hiç gösterilmediyse WPF'nin yüklenmesine yol açmamalı.
        if (_used) ui.Post(_ => CloseWindow(), null);
    }

    private void CloseWindow()
    {
        _window?.Close();
        _window = null;
    }
}

internal sealed class FallbackWindow : Window
{
    // Yüzde 100 ölçekte: menü penceresinin çevresindeki gölge payı, menünün arkasına giren bölüm, yana geçince bırakılan boşluk.
    private const int MenuShadow = 12, Overlap = 12, Gap = 4;

    private readonly PixelRect _menu;
    private readonly Win32.POINT _click;
    private readonly DispatcherTimer _timer;
    private readonly StackPanel _rows;
    private readonly Border _frame;
    private readonly Color _themeColor;

    public FallbackWindow(IReadOnlyList<MenuEntry> entries, PixelRect menu, Win32.POINT click, Action<int> chosen)
    {
        (_menu, _click) = (menu, click);
        bool light = UsesLightTheme();
        Brush text = Solid(light ? Color.FromRgb(0x1B, 0x1B, 0x1B) : Colors.White);

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;

        var rows = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
        for (int i = 0; i < entries.Count; i++)
            rows.Children.Add(Row(entries[i], i, text, light, chosen));
        _rows = rows;
        Content = _frame = new Border
        {
            Child = rows,
            Background = Solid(_themeColor = light ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x2C, 0x2C, 0x2C)),
            BorderBrush = Solid(light ? Color.FromArgb(0x20, 0, 0, 0) : Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
        };

        SourceInitialized += (_, _) =>
        {
            nint hwnd = new WindowInteropHelper(this).Handle;
            long style = Win32.GetWindowLongPtrW(hwnd, Win32.GWL_EXSTYLE);
            Win32.SetWindowLongPtrW(hwnd, Win32.GWL_EXSTYLE, (nint)(style | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW));
            Place(hwnd);
        };
        ContentRendered += (_, _) => Place(new WindowInteropHelper(this).Handle);

        // Windows menüsü kapanınca bu pencere de kapanır.
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Normal, (_, _) =>
        {
            if (JumpListLocator.Find(_click) is null) Close();
            else MatchMenuColor();
        }, Dispatcher);
        Closed += (_, _) => _timer.Stop();
    }

    private void Place(nint hwnd)
    {
        if (Win32.Monitor(Win32.MonitorFromPoint(_click, Win32.MONITOR_DEFAULTTONEAREST)) is not { } monitor)
            return;
        int shadow = (int)(MenuShadow * monitor.Scale), overlap = (int)(Overlap * monitor.Scale), gap = (int)(Gap * monitor.Scale);
        Width = (_menu.Width - 2 * shadow) / monitor.Scale;
        SizeToContent = SizeToContent.Height;

        var size = Layout(hwnd, attached: true);
        int left = _menu.Left + shadow;
        int top = _menu.Top + shadow + overlap - size.Height;
        if (top < monitor.WorkArea.Top)
        {
            // Üstte yer yoksa menünün yanına, ayrı bir kutu olarak geçer.
            size = Layout(hwnd, attached: false);
            top = _menu.Bottom - shadow - size.Height;
            left = _menu.Right - shadow + gap;
            if (left + size.Width > monitor.WorkArea.Right)
                left = _menu.Left + shadow - gap - size.Width;
        }
        Win32.SetWindowPos(hwnd, 0, left, top, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
    }

    private PixelRect Layout(nint hwnd, bool attached)
    {
        _frame.CornerRadius = attached ? new CornerRadius(8, 8, 0, 0) : new CornerRadius(8);
        _frame.BorderThickness = attached ? new Thickness(1, 1, 1, 0) : new Thickness(1);
        _rows.Margin = new Thickness(0, 2, 0, attached ? Overlap + 2 : 2);
        UpdateLayout();
        return Win32.WindowRect(hwnd);
    }

    // Menünün rengi arkasındaki içeriğe göre hafifçe değişir. Satır vurgularının ulaşmadığı sol kenar şeridinden okunur;
    // açılış animasyonu gibi geçici durumlarda okunan, temadan uzak renkler kullanılmaz.
    private void MatchMenuColor()
    {
        const int Tolerance = 24;
        double scale = Win32.Monitor(Win32.MonitorFromPoint(_click, Win32.MONITOR_DEFAULTTONEAREST))?.Scale ?? 1;
        nint screen = Win32.GetDC(0);
        uint value = Win32.GetPixel(screen, _menu.Left + (int)((MenuShadow + 2) * scale), (_menu.Top + _menu.Bottom) / 2);
        Win32.ReleaseDC(0, screen);

        var color = Color.FromRgb((byte)value, (byte)(value >> 8), (byte)(value >> 16));
        bool plausible = value != uint.MaxValue && Math.Abs(color.R - _themeColor.R) <= Tolerance
            && Math.Abs(color.G - _themeColor.G) <= Tolerance && Math.Abs(color.B - _themeColor.B) <= Tolerance;
        if (plausible && ((SolidColorBrush)_frame.Background).Color != color)
            _frame.Background = Solid(color);
    }

    private FrameworkElement Row(MenuEntry entry, int index, Brush foreground, bool light, Action<int> chosen)
    {
        if (entry.Kind == MenuEntryKind.Header)
            return new TextBlock { Text = entry.Text, FontSize = 12, Foreground = foreground, Opacity = 0.8, Margin = new Thickness(16, 6, 12, 4) };
        if (entry.Kind == MenuEntryKind.More)
            return new TextBlock { Text = entry.Text, FontSize = 12, Foreground = foreground, Opacity = 0.6, Margin = new Thickness(44, 4, 12, 6) };

        var content = new Grid();
        content.Children.Add(new TextBlock
        {
            Text = entry.Kind == MenuEntryKind.Window ? "\uE737" : "\uE7F4", FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = 16,
            Foreground = foreground, Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        content.Children.Add(new TextBlock
        {
            Text = entry.Text, Foreground = foreground, Margin = new Thickness(39, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var row = new Border
        {
            Child = content, Height = 28, Margin = new Thickness(4, 2, 4, 2), CornerRadius = new CornerRadius(4),
            Background = System.Windows.Media.Brushes.Transparent,
        };
        var hover = Solid(light ? Color.FromArgb(0x0F, 0, 0, 0) : Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF));
        row.MouseEnter += (_, _) => row.Background = hover;
        row.MouseLeave += (_, _) => row.Background = System.Windows.Media.Brushes.Transparent;
        // Basıldığı anda işlenir: tıklama Windows menüsünü, o da bu pencereyi kapatır.
        row.PreviewMouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            chosen(index);
            Close();
        };
        return row;
    }

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static bool UsesLightTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is 1;
    }
}
