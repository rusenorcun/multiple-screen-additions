# Windows Screen Additions

Windows 11'de çoklu ekran kullanımını kolaylaştıran, sistem tepsisinde çalışan uygulama.

## "Bu ekrana getir"

Görev çubuğundaki bir ikona sağ tıkladığında, uygulamanın başka ekrandaki penceresini tıkladığın ekrana getirir.
Birden fazla pencere varsa adları listelenir, en altta `Tümünü getir` bulunur. Taşınacak pencere yoksa menü değişmez.

Satırlar Windows'un kendi menüsüne eklenir. Bunun için uygulama açıkken menüyü çizen `ShellExperienceHost` sürecine
küçük bir modül yüklenir. Uygulama kapanınca satırlar kalkar; sistem dosyaları değişmez. Bu yöntem bir Windows
güncellemesinden sonra çalışmazsa aynı satırlar, menüye bitişen ve onun devamı gibi görünen bir pencerede gösterilir.

### Yönetici pencereleri

Görev Yöneticisi gibi yönetici yetkisiyle çalışan pencereleri taşımak için Windows izin ister. Böyle bir pencereyi ilk
kez getirmek istediğinde ya da tepsi menüsündeki `Yönetici pencerelerini de taşı` seçeneğinde bir kez UAC onayı verirsin.
Onayla şunlar kurulur, seçenek kapatılınca ikisi de silinir:

- `C:\Program Files\WindowsScreenAdditions\ScreenAdditions.Mover.exe`: yalnızca pencere taşıyan yardımcı
- `WindowsScreenAdditions-<kullanıcı SID>` adlı zamanlanmış görev: yardımcıyı yeniden onay istemeden çalıştırır

Ana uygulama normal yetkiyle çalışmaya devam eder. İzin açıkken hesabındaki diğer programlar da bu görevi kullanarak
yönetici pencerelerinin yerini değiştirebilir; başka bir şey yapamaz.

## Derleme ve çalıştırma

Gerekenler: .NET 11 SDK, Visual Studio 2026 C++ araçları, Windows 11 SDK.

```powershell
.\build.ps1
.\dist\WindowsScreenAdditions.exe
```

## Testler

```powershell
dotnet test tests\ScreenAdditions.Core.Tests
dotnet test tests\ScreenAdditions.App.Tests
```

`App.Tests` gerçek masaüstünde kısa süreli pencereler açar ve iki ekran ister.

## Sınırlar

- Yalnızca x64 Windows 11. Denendiği sürüm: 26H2 (26300.10253).
- Yanıt vermeyen pencereler taşınamaz; bildirim gösterilir.
- Menü klavyeyle ya da dokunmatikle açılırsa satır eklenmez.
- Antivirüs, modül yüklenmesi nedeniyle uyarı verebilir.

Ayarlar ve günlük: `%LOCALAPPDATA%\WindowsScreenAdditions`. Tasarım: `docs/superpowers/specs`.
