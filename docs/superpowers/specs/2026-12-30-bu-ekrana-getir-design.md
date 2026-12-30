# "Bu ekrana getir" tasarımı

Durum: 2026-12-30 tarihinde onaylandı.

## Amaç

Windows'ta çoklu ekran kullanımını kolaylaştıran bir uygulamanın ilk özelliği. Kullanıcı bir ekranın görev
çubuğundaki ikona sağ tıklar ve başka ekranda açık olan pencereyi o ekrana getirir.

**Hedefler**
- Komut, Windows'un sağ tık menüsünün içinde gerçek bir satır olarak görünür.
- Müdahale yalnızca uygulama açıkken sürer. Sistem dosyası ve Windows ayarı değişmez.
- Windows güncellemesi menüyü değiştirirse özellik kaybolmaz, yedek görünüme geçer.
- Yapı, sonraki çoklu ekran özelliklerinin eklenmesine uygundur.

**Şimdilik kapsam dışı**
- Kurulum paketi, kod imzalama, çoklu dil.
- Windows 10. Görev çubuğu farklıdır; ilgili kod ayrı tutulur ki sonradan eklenebilsin.
- Menünün klavye ya da dokunmatikle açılması.

**Olmaması gerekenler**
- Windows arayüzünü kararsızlaştırmak.
- Normal sağ tık menüsünü yavaşlatmak ya da engellemek.
- Yanlış pencereyi taşımak.

## Davranış

Hedef ekran, sağ tıklanan görev çubuğunun bulunduğu ekrandır.

| Uygulamanın durumu | Menüde görünen |
|---|---|
| Çalışmıyor ya da bütün pencereleri zaten bu ekranda | Hiçbir şey eklenmez |
| Başka ekranda 1 penceresi var | `Bu ekrana getir` |
| Başka ekranlarda birden fazla penceresi var | `Bu ekrana getir` başlığı, altında pencere adları, en altta `Tümünü getir` |

- Liste son kullanılandan eskiye sıralanır ve en fazla 8 pencere gösterir. Fazlası varsa sayısı yazılır;
  `Tümünü getir` hepsini kapsar.
- Simge durumundaki pencerenin ekranı, geri açılacağı konuma göre belirlenir.
- Diğer sanal masaüstlerindeki pencereler listelenmez.

**Yerleşim** (kullanıcının kararı: aynı durumu koru)
- Ekranı kaplayan pencere hedef ekranda da kaplar. Eski boyutuna döndürülürse yine hedef ekranda kalır.
- Normal pencere, çalışma alanına göre aynı oranlı konum ve boyutu alır ve ekran dışına taşmaz.
- Boyutu değiştirilemeyen pencere kendi boyutunu korur.
- Simge durumundaki pencere geri açılır. Taşınan pencere öne gelir.
- Ekranların ölçek yüzdeleri farklıysa hesaba katılır.
- Yönetici olarak çalışan pencere, kullanıcının bir kez onayladığı yardımcıyla taşınır; onay yoksa bildirimle söylenir.

## Yaklaşımlar

| | Artısı | Eksisi |
|---|---|---|
| A. Menüye bitişik düğme | Windows süreçlerine dokunmaz | Menünün gerçek satırı değildir |
| **B. Menünün içinde satır** | İstenen görünüm | Windows güncellemesi bozabilir, antivirüs uyarabilir |
| C. Ctrl + sağ tık menüsü | En basit | Kısayolu hatırlamak gerekir |

**Seçilen: B.** Kullanıcının koşulu, müdahalenin kalıcı olmamasıydı; kalıcı olması gerekseydi A seçilecekti.
Uyumluluk isteği nedeniyle A, B çalışmadığında devreye giren yedek olur. Bu ekleme bizim önerimizdir.

## Yapı

1. **Core** (C#, .NET): ekranlar, pencereler, menüde ne gösterileceği ve yerleşim hesabı. Arayüz içermez,
   birim testleri buradadır.
2. **App** (C#, WPF): tek kopya çalışır, sistem tepsisinde durur. Sağ tıklamayı algılar, düğmenin uygulama
   kimliğini erişilebilirlik arayüzünden (UI Automation) okur, menü satırlarını hazırlar, pencereyi taşır.
   Tepsi menüsü: açık/kapalı, Windows ile başlat, çıkış. Yedek görünümü (A) de bu çizer.
3. **ShellHook** (C++/WinRT, x64 DLL): menüyü çizen süreçte çalışır. Yalnızca hazır satırları ekler ve hangi
   satırın tıklandığını App'e bildirir. Karar vermez, pencere taşımaz.

4. **Mover** (C++, küçük exe): yönetici pencerelerini taşır. UAC onayıyla Program Files altına kurulur ve zamanlanmış
   görevle, yalnızca iş çıktığında çalışır. Ana uygulama yükseltilmez. .NET ile yazılmadı, çünkü yetkili bir .NET süreci
   kullanıcının ortam değişkenleri üzerinden başka kod yüklemeye zorlanabilir.

**Akış:** sağ tıklama → App satırları hazırlayıp ShellHook'a gönderir → menü açılırken satırlar eklenir →
tıklama App'e döner → pencere taşınır.

**Bağlanma:** Windows'un XAML tanılama arayüzü (`InitializeXamlDiagnosticsEx`) kullanılır. Süreç yeniden
başlarsa yeniden bağlanılır.

**Haberleşme:** adlandırılmış kanal. Erişim yalnızca bu kullanıcıya ve menü sürecinin paketine açılır.
ShellHook pencere adresi değil, o an gösterilen satırın numarasını yollar; listede olmayan pencere taşınamaz.

**Pencere eşleme:** pencereler, görev çubuğundaki gibi uygulama kimliğine göre gruplanır. Bunun için Windows'un
belgelenmemiş `IApplicationResolver` arayüzü kullanılır; yoksa pencerenin kimlik özelliği ve exe yolu denenir.
Eşleşme kesin değilse satır eklenmez.

## Kapanış ve hata durumları

- App kapanınca ya da çökünce kanal kopar; ShellHook eklediği satırları kaldırır ve pasif kalır. DLL, menü süreci
  yeniden başlayana kadar bellekte durabilir. Diskte ve ayarlarda iz kalmaz ("Windows ile başlat" açıksa onun
  başlangıç kaydı hariç).
- Satırlar yetişmezse menü eklemesiz açılır; menü hiçbir zaman bekletilmez.
- Bağlanma başarısızsa, menü yapısı tanınmazsa ya da süreç bağlandıktan sonra iki kez çökerse o Windows sürümünde
  B kapatılır ve A'ya geçilir. Tepsi bunu bildirir; kullanıcı yeniden denetebilir.

## Bu makinede doğrulananlar

- Windows 11 26H2, derleme 26300.10253. İki ekranda da görev çubuğu var ve düğmeler uygulama kimliğini veriyor.
- Menü bileşeni `JumpViewUI.dll`, `ShellExperienceHost` sürecinde yüklü. Süreçte imza ve modül yükleme
  kısıtlaması açık değil. Süreç AppContainer içinde çalışıyor.
- Visual Studio 2026 C++ araçları, Windows SDK 26100 ve .NET 11 SDK kurulu.

- Deneme modülüyle menüye satır eklendi, fare tıklaması uygulamaya ulaştı, bağlantı kopunca satır kalktı (30 Aralık 2026).

## Sıra

1. Küçük deneme: menüye tek satır ekle, tıklamayı al, kapanınca kaldır. Olmazsa A'ya geç ve kullanıcıya bildir.
2. Core: eşleme, menü kuralları, yerleşim ve testleri.
3. App ile ShellHook'u birleştir.
4. Yedek görünüm (A) ve otomatik geçiş.
5. Tepsi menüsü ve Windows ile başlatma.

## Doğrulama

- Birim testleri: menü kuralları, farklı çözünürlük, ölçek ve negatif koordinatlı ekranlarda yerleşim.
- Gerçek görev çubuğunda, iki yönde: tek pencere, çoklu pencere, ekranı kaplayan, simge durumunda, yönetici
  yetkili, mağaza uygulaması.
- App'i kapatma ve zorla sonlandırma, `ShellExperienceHost` yeniden başlaması, yedek görünüme geçiş.
- Testler yalnızca bu Windows sürümünde yapılabilir. Diğer Windows 11 sürümleri hedeflenir ama denenmiş sayılmaz.
