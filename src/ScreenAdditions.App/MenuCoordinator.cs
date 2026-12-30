using System.Diagnostics;
using System.Threading.Channels;
using ScreenAdditions.App.Hook;
using ScreenAdditions.App.Native;
using ScreenAdditions.App.Taskbar;
using ScreenAdditions.Core;

namespace ScreenAdditions.App;

/// <summary>Satırları menü dışında gösteren yedek görünüm.</summary>
internal interface IFallbackView
{
    void Show(IReadOnlyList<MenuEntry> entries, PixelRect menu, Win32.POINT click, Action<int> chosen);
    void Close();
}

/// <summary>Sağ tıklamadan pencerenin taşınmasına kadar olan akışı yürütür.</summary>
internal sealed class MenuCoordinator : IDisposable
{
    private static readonly TimeSpan MenuOpenTimeout = TimeSpan.FromMilliseconds(1500), ShownTimeout = TimeSpan.FromMilliseconds(800),
        Patience = TimeSpan.FromMilliseconds(600);

    private enum InMenu { Shown, TooLate, Failed }

    private sealed record Offer(int Sequence, Win32.POINT Click, IReadOnlyList<MenuEntry> Entries, nint Target, TaskCompletionSource<InMenu> Outcome)
    {
        /// <summary>Satırlar yedek görünümde gösterildi; menüye ayrıca eklenmemeli.</summary>
        public volatile bool InFallback;
    }

    private readonly Settings _settings;
    private readonly IFallbackView _fallback;
    private readonly Action<string> _notify;
    private readonly Func<string, bool> _askPermission;
    private readonly WindowCatalog _catalog = new(new AppIdResolver());
    private readonly HookHost _hook = new();
    private readonly HookHealth _health = new();
    private readonly RightClickWatcher _watcher;
    private readonly Channel<Win32.POINT> _clicks =
        Channel.CreateBounded<Win32.POINT>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });
    private CancellationTokenSource _current = new();
    private volatile Offer? _offer;
    private int _sequence;

    /// <param name="askPermission">Adı verilen yönetici penceresi için kurulum onayı ister; arka planda çağrılır.</param>
    public MenuCoordinator(Settings settings, IFallbackView fallback, Action<string> notify, Func<string, bool> askPermission)
    {
        (_settings, _fallback, _notify, _askPermission) = (settings, fallback, notify, askPermission);
        _hook.Message += OnHookMessage;
        _hook.Disconnected += crashed =>
        {
            if (crashed) Unreliable(_health.Crash);
            _ = PrepareAsync();
        };
        _ = Task.Run(PrepareAsync);
        _ = Task.Run(ProcessClicksAsync);
        _watcher = new RightClickWatcher(point =>
        {
            if (_settings.Enabled) _clicks.Writer.TryWrite(point);
        });
    }

    public bool UsingFallback => _settings.FallbackBuild == Settings.CurrentBuild;

    public void SetEnabled(bool enabled)
    {
        _settings.Enabled = enabled;
        _settings.Save();
        if (enabled) _ = Task.Run(PrepareAsync);
        else Withdraw();
    }

    public void RetryInMenu()
    {
        _health.Reset();
        _settings.FallbackBuild = null;
        _settings.Save();
        _ = Task.Run(PrepareAsync);
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _clicks.Writer.TryComplete();
        Withdraw();
    }

    private void Withdraw()
    {
        _current.Cancel();
        _offer = null;
        _fallback.Close();
        _hook.Detach();
    }

    /// <summary>İlk sağ tıklamada satırların yetişmesi için yavaş ilk çağrıları ve bağlanmayı önceden yapar.</summary>
    private async Task PrepareAsync()
    {
        if (!_settings.Enabled || UsingFallback)
            return;
        _catalog.Windows();
        TaskbarButtonReader.WarmUp();
        try
        {
            // Oturum açılışında ya da menü süreci yeniden başlarken sürecin hazır olması zaman alabilir.
            for (int attempt = 0; attempt < 5 && _settings.Enabled && !_hook.Connected; attempt++)
            {
                HostPackage.Wake();
                if (await _hook.TryAttachAsync())
                    return;
                await Task.Delay(TimeSpan.FromSeconds(3));
            }
        }
        catch (Exception e) { Log.Write($"önceden bağlanılamadı: {e.Message}"); }
    }

    private async Task ProcessClicksAsync()
    {
        await foreach (var point in _clicks.Reader.ReadAllAsync())
        {
            _current.Cancel();
            _current = new CancellationTokenSource();
            _offer = null;
            _fallback.Close();
            _ = OfferSafelyAsync(point, _current.Token);
        }
    }

    private async Task OfferSafelyAsync(Win32.POINT point, CancellationToken cancel)
    {
        try { await OfferAsync(point, cancel); }
        catch (OperationCanceledException) { }
        catch (Exception e) { Log.Write($"menü hazırlanamadı: {e}"); }
    }

    private async Task OfferAsync(Win32.POINT point, CancellationToken cancel)
    {
        var watch = Stopwatch.StartNew();
        int sequence = Interlocked.Increment(ref _sequence);
        // Menü boyunu tıklamadan 50-100 ms sonra belirler ve sonradan büyümez. Hazırlık uzarsa satırları beklemesi istenir.
        await _hook.SendAsync(MenuProtocol.FormatExpect(sequence));

        nint target = Win32.MonitorFromPoint(point, Win32.MONITOR_DEFAULTTONEAREST);
        IReadOnlyList<MenuEntry> entries = [];
        try
        {
            if (TaskbarButtonReader.AppIdAt(point) is { } appId)
                entries = MenuPlanner.Build(_catalog.Windows(), appId, target);
        }
        finally
        {
            if (entries.Count == 0)
                await _hook.SendAsync(MenuProtocol.FormatMenu(sequence, [])); // Bekleyen menü hemen açılsın.
        }
        cancel.ThrowIfCancellationRequested();
        if (entries.Count == 0)
            return;

        var offer = new Offer(sequence, point, entries, target, new(TaskCreationOptions.RunContinuationsAsynchronously));
        _offer = offer;
        long prepared = watch.ElapsedMilliseconds;

        var inMenu = UsingFallback ? Task.FromResult(InMenu.Failed) : ShowInMenuAsync(offer, cancel);
        var menu = await WaitForMenuAsync(point, cancel);
        // Menü süreci yeni başlıyorsa bağlanma uzayabilir; kullanıcı o sırada satırsız menüye bakmasın.
        await Task.WhenAny(inMenu, Task.Delay(Patience, cancel));
        cancel.ThrowIfCancellationRequested();
        if (inMenu.IsCompleted && await inMenu == InMenu.Shown)
        {
            _health.Success();
            Log.Write($"menüde gösterildi: {entries.Count} satır, hazırlık {prepared} ms, toplam {watch.ElapsedMilliseconds} ms");
            return;
        }

        if (menu is null || JumpListLocator.Find(point) is null)
        {
            Log.Write($"menü açılmadı ya da hemen kapandı, {watch.ElapsedMilliseconds} ms");
            return;
        }
        offer.InFallback = true;
        if (_hook.Connected)
            await _hook.SendAsync(MenuProtocol.FormatMenu(sequence, []));
        _fallback.Show(entries, menu.Value, point, index => _ = Task.Run(() => Choose(offer, index)));
        Log.Write($"yedek görünümde gösterildi: {entries.Count} satır, hazırlık {prepared} ms, toplam {watch.ElapsedMilliseconds} ms");

        if (!UsingFallback && await inMenu == InMenu.Failed)
            Unreliable(_health.Miss);
    }

    private async Task<InMenu> ShowInMenuAsync(Offer offer, CancellationToken cancel)
    {
        // Bağlanma tıklamadan bağımsızdır; yeni bir tıklama süren denemeyi iptal etmez.
        if (!await _hook.TryAttachAsync().WaitAsync(cancel))
            return InMenu.Failed;
        if (offer.InFallback)
            return InMenu.TooLate;
        await _hook.SendAsync(MenuProtocol.FormatMenu(offer.Sequence, offer.Entries));
        var outcome = offer.Outcome.Task;
        // İleti gittiği halde yanıt gelmemesi, menü yapısının tanınmadığını gösterir.
        return await Task.WhenAny(outcome, Task.Delay(MenuOpenTimeout + ShownTimeout, cancel)) == outcome ? await outcome : InMenu.Failed;
    }

    private static async Task<PixelRect?> WaitForMenuAsync(Win32.POINT point, CancellationToken cancel)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < MenuOpenTimeout)
        {
            if (JumpListLocator.Find(point) is { } rect)
                return rect;
            await Task.Delay(30, cancel);
        }
        return null;
    }

    private void Unreliable(Action record)
    {
        record();
        if (!_health.ShouldFallBack || UsingFallback)
            return;
        _settings.FallbackBuild = Settings.CurrentBuild;
        _settings.Save();
        _hook.Detach();
        Log.Write($"yedek görünüme geçildi: {Settings.CurrentBuild}");
        _notify("Menü içi görünüm bu Windows sürümünde çalışmadı. Düğme artık menünün üstünde gösterilecek.");
    }

    private void OnHookMessage(HookMessage message)
    {
        switch (message.Kind)
        {
            case HookMessageKind.Shown when _offer is { } offer && offer.Sequence == message.Sequence:
                offer.Outcome.TrySetResult(InMenu.Shown);
                break;
            case HookMessageKind.Late when _offer is { } offer && offer.Sequence == message.Sequence:
                offer.Outcome.TrySetResult(InMenu.TooLate);
                break;
            case HookMessageKind.Click when _offer is { } offer && offer.Sequence == message.Sequence:
                _ = Task.Run(() => Choose(offer, message.Index));
                break;
            case HookMessageKind.Error:
                Log.Write($"ShellHook: {message.Text}");
                break;
        }
    }

    private void Choose(Offer offer, int index)
    {
        // Her teklif bir kez kullanılır; çift tıklama pencereyi iki kez taşımaz.
        if (index >= offer.Entries.Count || offer.Entries[index].Windows.Count == 0
            || Interlocked.CompareExchange(ref _offer, null, offer) != offer)
            return;

        var results = offer.Entries[index].Windows.Select(w => (Window: w, Result: WindowMover.Move(w, offer.Target))).ToList();
        Log.Write($"taşıma: {string.Join(", ", results.Select(r => r.Result))}");

        CloseMenu(offer.Click);
        MoveElevated(results, offer.Target);
        // Sondan başlanır ki en son kullanılan pencere en üstte kalsın.
        BringToFront([.. results.Where(r => r.Result == MoveResult.Moved).Select(r => r.Window).Reverse()]);
        if (Explain(results) is { } text)
            _notify(text);
    }

    private void MoveElevated(List<(nint Window, MoveResult Result)> results, nint target)
    {
        var denied = results.Where(r => r.Result == MoveResult.AccessDenied).Select(r => r.Window).ToList();
        if (denied.Count == 0 || !(ElevatedMover.Installed || (_askPermission(Win32.Title(denied[0])) && ElevatedMover.Install())))
            return;
        ElevatedMover.Move(denied, target);
        for (int i = 0; i < results.Count; i++)
        {
            if (results[i].Result == MoveResult.AccessDenied && Win32.MonitorFromWindow(results[i].Window, Win32.MONITOR_DEFAULTTONEAREST) == target)
                results[i] = (results[i].Window, MoveResult.Moved);
        }
        Log.Write($"yönetici taşıması: {string.Join(", ", results.Select(r => r.Result))}");
    }

    private static string? Explain(List<(nint Window, MoveResult Result)> results)
    {
        var lines = results.Select(f => f.Result switch
        {
            MoveResult.AccessDenied => $"“{Win32.Title(f.Window)}” yönetici olarak çalıştığı için taşınamadı.",
            MoveResult.NotResponding => $"“{Win32.Title(f.Window)}” yanıt vermediği için taşınamadı.",
            _ => null,
        }).OfType<string>().ToList();
        return lines.Count == 0 ? null : string.Join(Environment.NewLine, lines);
    }

    // Windows menüsü satırımıza tıklanınca kendiliğinden kapanmaz ve açıkken başka pencerenin öne gelmesini engeller.
    private static void CloseMenu(Win32.POINT click)
    {
        // Yedek pencereye tıklandıysa menü zaten kapanıyordur; Esc o sırada başka bir uygulamaya gidebilir.
        if (WaitForClose(click, 150))
            return;
        Win32.PressEscape();
        WaitForClose(click, 500);
    }

    private static bool WaitForClose(Win32.POINT click, int milliseconds)
    {
        var watch = Stopwatch.StartNew();
        while (JumpListLocator.Find(click) is not null)
        {
            if (watch.ElapsedMilliseconds >= milliseconds)
                return false;
            Thread.Sleep(10);
        }
        return true;
    }

    private static void BringToFront(IReadOnlyList<nint> windows)
    {
        if (windows.Count == 0)
            return;
        foreach (nint window in windows)
            Win32.SetForegroundWindow(window);
        // Kapanan menü odağı kısa süre sonra önceki pencereye geri verebilir.
        nint front = windows[^1];
        for (int attempt = 0; attempt < 10; attempt++)
        {
            Thread.Sleep(30);
            if (Win32.GetForegroundWindow() != front)
                Win32.SetForegroundWindow(front);
        }
        if (Win32.GetForegroundWindow() != front)
            Log.Write("taşınan pencere öne getirilemedi");
    }
}
