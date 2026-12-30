# "Bu ekrana getir" uygulama planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Görev çubuğu sağ tık menüsüne, başka ekrandaki pencereyi tıklanan ekrana getiren satırlar eklemek.

**Architecture:** C# uygulaması sağ tıklamayı algılar, satırları hazırlar ve pencereyi taşır. `ShellExperienceHost` içine XAML tanılama arayüzüyle yüklenen C++ modülü satırları çizer ve tıklamayı kanaldan bildirir. Modül çalışmazsa aynı satırları uygulamanın kendi penceresi gösterir.

**Tech Stack:** .NET 11, WPF, WinForms NotifyIcon, UI Automation, C++20/WinRT (VS 2026, SDK 26100), xUnit.

**Spec:** `docs/superpowers/specs/2026-12-30-bu-ekrana-getir-design.md`

## Global Constraints

- Yalnızca x64 ve Windows 11. Sistem dosyası ve Windows ayarı değişmez.
- Metinler aynen: `Bu ekrana getir`, `Tümünü getir`, `+N pencere daha`. Listede en fazla 8 pencere.
- Menü hiçbir zaman bekletilmez; bütün hazırlık arka planda yapılır.
- Kullanıcı onayı olmadan commit ve push yapılmaz.

## Denemeden öğrenilenler

- Bağlanma, menü süreci askıdayken `0x80070490` döner; sağ tıktan sonra yeniden denenince yaklaşık 50 ms'de olur.
- Satır yeri: `JumpViewUI.SystemItemListView` öğesinin `Header` özelliği. Aynı öğe birden çok kez bildirilebilir.
- Tıklama menüyü kapatmaz; hedef pencerenin öne gelmesi kapatır.

## Review Focus

- Aynı uygulamanın menüsü açıkken başka ikona sağ tıklama: yeni uygulamanın satırları görünür (Görev 4).
- Menü klavyeyle açılınca önceki uygulamanın satırları görünmez (Görev 4).
- Yanıt vermeyen pencere: uygulama kilitlenmez, bildirim çıkar (Görev 2).
- Negatif koordinatlı ekran: konum doğru hesaplanır (Görev 1).
- Pencere adında sekme ya da satır sonu: ileti bozulmaz (Görev 1).

## Dosyalar

| Yol | Sorumluluk |
|---|---|
| `src/ScreenAdditions.Core/` | `Geometry.cs`, `PlacementCalculator.cs`, `MenuPlanner.cs`, `MenuProtocol.cs`, `HookHealth.cs` |
| `src/ScreenAdditions.App/Native/` | P/Invoke, `AppIdResolver.cs`, `WindowCatalog.cs`, `WindowMover.cs` |
| `src/ScreenAdditions.App/Taskbar/` | `RightClickWatcher.cs`, `TaskbarButtonReader.cs`, `JumpListLocator.cs` |
| `src/ScreenAdditions.App/Hook/` | `HookHost.cs` (bağlanma ve kanal) |
| `src/ScreenAdditions.App/` | `MenuCoordinator.cs`, `FallbackWindow.cs`, `TrayIcon.cs`, `Settings.cs`, `App.cs` |
| `src/ScreenAdditions.ShellHook/` | `hook.cpp`, `hook.def`, `build.ps1` |
| `tests/` | `ScreenAdditions.Core.Tests`, `ScreenAdditions.App.Tests` |

### Task 1: Core

**Interfaces (Produces):**
- `record struct PixelRect(int Left, int Top, int Right, int Bottom)`
- `record MonitorInfo(nint Handle, PixelRect Bounds, PixelRect WorkArea, double Scale)`
- `PlacementCalculator.Map(PixelRect window, MonitorInfo from, MonitorInfo to, bool resizable) : PixelRect`
- `record WindowInfo(nint Handle, string Title, string AppId, nint Monitor)`
- `MenuPlanner.Build(IEnumerable<WindowInfo> byRecency, string appId, nint target) : IReadOnlyList<MenuEntry>`
- `record MenuEntry(MenuEntryKind Kind, string Text, IReadOnlyList<nint> Windows)`; tür: `Action`, `Header`, `Window`, `More`, `All`
- `MenuProtocol.FormatMenu(int seq, IReadOnlyList<MenuEntry>) : string`, `MenuProtocol.Parse(string) : HookMessage?`
- `HookHealth(int maxMisses = 3, int maxCrashes = 2)`: `Success()`, `Miss()`, `Crash()`, `Reset()`, `bool ShouldFallBack`

- [ ] Testleri yaz: tek pencere, çoklu pencere, aynı ekran, 8 sınırı, kimlikte büyük/küçük harf; oranlı yerleşim, negatif koordinat, tam ekran, sabit boyut, taşma; ileti temizliği ve bozuk ileti; yedeğe geçiş eşikleri.
- [ ] `dotnet test tests/ScreenAdditions.Core.Tests` başarısız olsun, kodu yaz, geçsin.

### Task 2: Pencereler

**Interfaces (Produces):**
- `AppIdResolver.ForWindow(nint) : string?`
- `WindowCatalog.Windows() : IReadOnlyList<WindowInfo>` (yeniden eskiye), `WindowCatalog.Monitors()`
- `WindowMover.Move(nint window, nint targetMonitor) : MoveResult`; `Moved`, `AccessDenied`, `NotResponding`, `Gone`

- [ ] Gerçek pencereli testler: görev çubuğundaki çalışan uygulama kimlikleri katalogda bulunur; test penceresi iki yönde normal, kaplayan ve simge durumunda taşınır; yanıt vermeyen pencere 2 saniye içinde `NotResponding` döner.
- [ ] `dotnet test tests/ScreenAdditions.App.Tests` geçsin.

### Task 3: ShellHook

**Interfaces:** başlangıç verisi `kanalAdı|uygulamaPid`. Gelen: `menu\t<seq>\t<tür><metin>...`. Giden: `ready`, `shown\t<seq>`, `click\t<seq>\t<sıra>`, `error\t<metin>`.

- [ ] Satır bir kez ve en geç 3 saniye içinde gösterilir; sonraki açılışta kalkar.
- [ ] Kanal kopunca satırlar kaldırılır ve ağaç dinlemesi bırakılır.
- [ ] `build.ps1` DLL'i üretir ve uygulama paketlerine okuma izni verir.

### Task 4: Birleştirme

**Interfaces:** `HookHost.TryAttachAsync()`, `HookHost.Send(string)`, olaylar `Message`, `Disconnected`; `MenuCoordinator` hepsini bağlar.

- [ ] Kanala yalnızca bu kullanıcı ve `ShellExperienceHost` paketi erişir; bağlanan sürecin kimliği denetlenir.
- [ ] Tıklamadaki sıra numarası güncel menüye ait değilse yok sayılır.
- [ ] Gerçek görev çubuğunda: tek ve çoklu pencere, menü açıkken başka ikon, klavyeyle açma.

### Task 5: Yedek görünüm

- [ ] `shown` 800 ms içinde gelmezse aynı satırlar menünün hemen üstündeki pencerede gösterilir; menü kapanınca o da kapanır.
- [ ] `HookHealth` eşiği aşılırsa o Windows derlemesi ayarlara yazılır ve bildirim çıkar.

### Task 6: Tepsi ve başlangıç

- [ ] Menü: `Etkin`, `Windows ile başlat`, `Menü içi görünümü yeniden dene` (yalnızca yedekteyken), `Çıkış`. Tek kopya çalışır.

### Task 7: Uçtan uca doğrulama

- [ ] Spec'teki "Doğrulama" listesi gerçek görev çubuğunda çalıştırılır, sonuçlar raporlanır.
- [ ] `README.md`: derleme, çalıştırma, sınırlar.
