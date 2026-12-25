# PC Ekspertiz: Teknik doküman

C# WPF, .NET Framework 4.8, AnyCPU, NuGet paketi yok. Çıktı tek dosya: `Uygulama\PCEkspertiz.exe`.

## Derleme ve test

```
dotnet build PCEkspertiz.csproj -c Release      # exe'yi Uygulama\ klasörüne kopyalar
dotnet run --project Tests/CoreTests -c Release # konsol testleri; hata varsa çıkış kodu 1
sh docs/goruntu-al.sh                           # görünmez ekran görüntüleri (Git Bash)
```

Derlemenin yanında oluşan `.exe.config` dağıtılmaz, gerekmez.

## Yapı

| Yer | İş |
|---|---|
| `Core/` | Arayüzden ve Windows'tan bağımsız: ayrıştırıcılar, ilan eşleştirme, eşikler (`Judge.cs`), klavye düzeni ve oturumu, HTML rapor |
| `Probe/` | Windows'tan okuma: disk IOCTL'leri, WMI, pil, klavye kancası |
| `UI/` | Panel (`MainWindow`), klavye çizimi, piksel penceresi, tema (`Pal.cs`, `Theme.xaml`), örnek veri |
| `Tests/CoreTests` | `Core` ile `KeyboardHook.cs` dosyalarını bağlayıp örnek veriyle sınar |

Üç okuma ayrı arka plan görevinde çalışır. Kaynak hatası yutulur, alan `null` kalır ve "okunamadı" yazılır.

## Açılış

Manifest `asInvoker`. Yönetici değilse `App.Elevate()` uygulamayı `runas` ve `--yukseltildi` ile yeniden başlatır; UAC reddedilirse kısıtlı modda sürer. `--yukseltme-yok` yükseltmeyi atlar.

## Veri kaynakları

**Disk** (`DiskProbe`, yalnız okur)

1. Temel bilgi: `\\.\PhysicalDriveN` 0 erişimle açılır, `IOCTL_STORAGE_QUERY_PROPERTY` (tanım, seek penalty) ve `IOCTL_DISK_GET_DRIVE_GEOMETRY_EX`. `MSFT_PhysicalDisk` ve `Win32_DiskDrive` ile tamamlanır.
2. NVMe (ve RAID/SCSI görünenler): protokole özgü sorgu, günlük sayfası 0x02. Önce okuma/yazma tanıtıcısı, olmazsa 0 erişimli tanıtıcı.
3. SATA/ATA: `SMART_RCV_DRIVE_DATA` D0h/D1h, olmazsa `IOCTL_ATA_PASS_THROUGH`.
4. Eksik alanlar: `MSFT_PhysicalDisk` ile ilişkili `MSFT_StorageReliabilityCounter`.

Notlar:
- SSD ömrü: Samsung'da 177, 231, 233; diğerlerinde 231, 202, 233, 177 sırası. 1–100 dışındaki normalize değer kullanılmaz (0 dahil); geçerli öznitelik kalmazsa ömür "okunamadı" olur.
- 241 birimi: HDD, Samsung, 246 ve 5×10⁶'dan büyük ham değerlerde LBA; Intel'de 32 MiB; kalanında GiB. Sezgisel olduğundan arayüzde "yaklaşık" yazar.
- Toshiba/KIOXIA SATA SSD'de 241'in birimi doğrulanmadı (KIOXIA-EXCERIA SATA SSD: GiB sayınca 240 TB yazma ömrünü aşan rakam çıkıyor); değer gösterilmez, "birimi belirsiz" yazılır. Bu model ömür (231 vb.) ve sektör (5, 197, 198) özniteliklerini de bildirmez; yalnız 9, 12, 167, 168, 169, 173, 192, 194, 241 gelir.
- SMART tablosu okunduğu halde eksik kalan alan "disk bildirmiyor" (`Fmt.Missing`), tablo hiç okunamadıysa "okunamadı" yazılır.
- Çalışma saati 300.000'i aşarsa birim bilinmiyor sayılır.
- SATA'da WMI `Wear = 0` "bildirilmedi" kabul edilir, %100 sağlık gösterilmez.
- USB, SD, sanal disk ve depolama havuzu `External` sayılır.

**Donanım** (`HardwareProbe`): WMI `cimv2`. VRAM: `Enum\<PNPDeviceID>\Driver` değerinden sınıf anahtarı bulunur, `HardwareInformation.qwMemorySize` okunur; `AdapterRAM` yalnız 4 GB altında yedektir. Lenovo'da ürün adı `Win32_ComputerSystemProduct.Version` alanındadır. Etkinleştirme: `SoftwareLicensingProduct.LicenseStatus = 1`.

**Pil** (`BatteryProbe`): varlık, şarj ve priz `GetSystemPowerStatus`; kapasite `root\wmi` sınıfları; eksik alan kalırsa `powercfg /batteryreport /xml` (geçici dosya `finally` içinde silinir).

## Eşikler

Tek yer `Core/Judge.cs`; kullanıcıya dönük tablo `KULLANIM.md` içindedir. İstenen eşiklere eklenen kurallar:

- Bekleyen sektör > 10 veya yeniden atanmış > 100: Sorunlu.
- SMART ön arıza özniteliği üretici sınırına inmişse: Sorunlu.
- NVMe yedek blok, üretici sınırının altındaysa: Sorunlu.
- Ömür yüzdesi bildirmeyen SATA SSD: Dikkat. Sektör sayaçları da yoksa "hata sayaçları temiz" denmez.
- Kayıp tam %0 iken döngü 100'den çoksa: Dikkat (pil gerçek kapasiteyi bildirmiyor olabilir).
- Dizüstünde pil algılanmazsa: Dikkat. Masaüstünde "Pil yok" olur, sayaçlara katılmaz.

## İlan eşleştirme

`Core/ListingMatcher.cs`. Metin önce büyük harfe çevrilir, Türkçe harfler ve aksanlar sadeleşir (`ç`→`C`, `ı`/`İ`→`I`).

**İşlemci ve ekran kartı** (`CompareName`): iki ad da aynı ayrıştırıcıdan geçer; seri (GTX, i7, Ryzen 5), model numarası (ön harf + rakam + sonek), nesil ve VRAM çıkarılır. Bitişik, boşluklu ve tireli yazım aynı sonucu verir. GHz, MB, W, çekirdek sayısı, yıl gibi sayılar atılır; tanınmayan kelimeler sonucu etkilemez.

| Sonuç | Koşul |
|---|---|
| `Mismatch` ✗ | Farklı seri, numara, yazılmış ve farklı sonek (7700K ↔ 7700HQ, 1070 Ti ↔ 1070), nesil ya da VRAM |
| `Caution` ! | Numara aynı, ilanda sonek/ön harf/Max-Q yok ama gerçek modelde var; ya da gerçek ad numara içermiyor (UHD 620 ↔ "UHD Graphics") |
| `Unknown` | İlanda tanınan belirteç yok ya da gerçek ad modeli göstermiyor ("AMD Radeon(TM) Graphics") |
| `Match` ✓ | En az bir belirteç doğrulandı, çelişki yok |

Birden çok kartta en iyi sonuç geçerlidir. Yeni sonek ya da seri çıkarsa `Suffixes`, `Groups` ve `Vendors` listelerine eklenir.

**RAM ve disk** (`ParseSizes`): GB/TB birimli sayı varsa yalnız birimliler boyuttur. Birimsiz tam sayı, `+` ile ayrılan parçada tek başınaysa kabul edilir (diskte 8 ve altı TB). Ondalıklı birimsiz sayı (4.0, 2.5), M.2 ve Gb/s sayılmaz. Parantez içi döküm toplama eklenmez. Tolerans: RAM %8 (en az 0,5 GB), disk %5.

`Judge.Hardware`: ✗ varsa Sorunlu; yoksa `Caution` ya da `Unknown` varsa Dikkat.

## Klavye kancası

`KeyboardHook` kendi iş parçacığında ileti döngüsü çalıştırır; arayüz takılsa da Windows kancayı zaman aşımıyla düşürmez. Yalnız ana pencere etkinken tuş yutar. Basılışı yutulmamış tuşun bırakılışı geçirilir, böylece tuş sistemde basılı kalmaz. Pencere kapanışında, uygulama çıkışında ve yakalanmamış hatada kaldırılır; süreç zorla sonlanırsa Windows kaldırır.

Faresiz çıkış: Esc'nin yutulan ilk basışında 2 saniyelik zamanlayıcı kurulur (`ExitHoldMs`), bırakılınca iptal edilir. Süre dolunca `ExitHeld` olayı gelir, panel testi bitirir ve Esc'yi çalışıyor sayar. Tuş yinelemesine dayanmaz.

Tuş kimliği tarama kodu + extended bayrağıdır. AltGr'nin sahte Ctrl'ü (0x21D) ve sahte Shift (0x22A, E0 2A) yok sayılır.

## Görünmez mod

| Değişken | Etki |
|---|---|
| `PCEKSPERTIZ_SHOT=<png>` | Yükseltme istemez, ekran dışında tarar, PNG yazar, kapanır. Hata: `<png>.hata.txt`, çıkış kodu 2 |
| `PCEKSPERTIZ_DEMO=1` | Pilli dizüstü örnek verisi; panelde ve raporda "örnek veri" uyarısı çıkar |
| `PCEKSPERTIZ_BOYUT=1366x700` | Pencere içi boyut; yoksa bütün içerik 1320 genişlikte çizilir |
| `PCEKSPERTIZ_OLCEK=1.5` | Çıktı çözünürlüğü |
| `PCEKSPERTIZ_RAPOR=<html>` | Raporu da yazar, tarayıcı açmaz |
| `PCEKSPERTIZ_KLAVYE=bitti` / `sinama` | Örnek veride eksik tuş listesi / Esc ile çıkış (Windows'a kurulmamış kancayla, tuş yutmadan) ve gerçek kancayla tam test akışı (kalırsa çıkış kodu 3) |
| `PCEKSPERTIZ_NUMPAD=1` | Örnek veride sayısal tuş takımı |
| `PCEKSPERTIZ_EKRAN=piksel` | Piksel testinin ilk karesi |

`docs/goruntuler/gercek.*` geliştirme bilgisayarının donanım bilgilerini içerir; paylaşmayın.

## Bilinen sınırlar

- Exe imzasızdır; SmartScreen uyarısı çıkabilir.
- Intel RST/RAID arkasındaki bazı disklerde SMART okunamaz.
- eMMC depolamada yalnız Windows sayaçları denenir.
- USB'ye bağlı UPS, masaüstünde pil gibi görünebilir.
- Birden çok ekranda çözünürlük birincil ekrana aittir, inç yazılmaz.
