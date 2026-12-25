# PC Ekspertiz

İkinci el bilgisayar alırken diski, donanımı, klavyeyi, ekranı ve pili **satıcının yanında, birkaç dakikada** kontrol eden araç.

> **Tek dosya, kurulum yok.** Bütün araç tek bir `PCEkspertiz.exe` dosyasıdır (yaklaşık 175 KB). Kurulum sihirbazı, ek DLL, çalışma zamanı indirmesi ya da internet gerekmez. USB belleğe kopyalayın, çift tıklayın, çalışır. Satıcının bilgisayarına hiçbir şey kurulmaz; kayıt defterine ve AppData'ya yazılmaz.

![Panel: örnek veriyle](docs/goruntuler/demo.png)

*Görüntüdeki değerler örnek veridir.*

## İndirme

[Releases](../../releases/latest) sayfasından `PCEkspertiz.exe` dosyasını indirin. Windows 10 (1903 ve sonrası) veya Windows 11 yeterlidir; gereken .NET Framework 4.8 bu sürümlerde hazır gelir.

## İçindekiler

Beş kontrol tek panelde, hepsi aynı exe'nin içinde:

| Bölüm | Ne yapar |
|---|---|
| **Disk** | NVMe sağlık günlüğü ve SATA SMART değerlerini doğrudan diskten okur: kalan ömür, çalışma saati, açılma sayısı, yazılan veri, sıcaklık, yeniden atanmış / bekleyen / düzeltilemeyen sektörler, kritik uyarılar. Yalnız okur, diske yazmaz. |
| **Donanım ve ilan karşılaştırması** | İşlemci, ekran kartı (gerçek VRAM ile), RAM modülleri, diskler, model, seri no, ekran, BIOS ve Windows etkinleştirme durumu. İlanda yazanı kutuya girersiniz; araç gerçek donanımla karşılaştırır: ✓ uyuyor, ✗ uymuyor, ! model eksik yazılmış (`i7-7700` ↔ `i7-7700HQ`, `GTX 1070` ↔ `GTX 1070 Ti`). |
| **Klavye testi** | Ekrandaki Türkçe Q klavyede her tuş basılınca işaretlenir; basılmayan tuş hemen görünür. Sayısal tuş takımı desteklenir. Fare bozuksa Esc'yi 2 saniye basılı tutarak çıkılır. |
| **Ölü piksel testi** | Altı düz renk tam ekran gösterilir; ölü ya da takılı piksel aranır. |
| **Pil** | İlk kapasite, bugünkü kapasite, kapasite kaybı yüzdesi, döngü sayısı, şarj durumu, kimya ve üretici. |
| **Rapor** | Sonuçların tamamı tek bir HTML dosyası olarak USB belleğe kaydedilir. |

Her bölüm tek bakışta okunan bir sonuç verir: **✓ İyi**, **! Dikkat**, **✗ Sorunlu**, **○ Bekliyor**, **– Veri yok**. Okunamayan değer "iyi" sayılmaz, açıkça "okunamadı" yazılır.

## Kullanım

1. `PCEkspertiz.exe` dosyasını USB belleğe kopyalayın. Başka dosya gerekmez.
2. Satıcının bilgisayarında çift tıklayın, yönetici iznine **Evet** deyin (Hayır derseniz de açılır, bazı disk değerleri okunamaz).
3. Disk, donanım ve pil birkaç saniyede kendiliğinden okunur. İlan bilgilerini girin, klavye ve piksel testini yapın, raporu kaydedin.

Ayrıntılı adımlar, eşik tablosu ve bilinen sınırlar: [KULLANIM.md](KULLANIM.md)

## Testler

- **252 otomatik test** (`Tests/CoreTests`): SMART ve NVMe ayrıştırıcıları, ilan eşleştirme, eşikler, klavye düzeni ve kancası, HTML rapor.
- **Görünmez arayüz sınaması** (`docs/goruntu-al.sh`): panel, dar ekran, piksel testi ve gerçek klavye kancasıyla tam test akışı pencere açmadan çalıştırılır.

```
dotnet build PCEkspertiz.csproj -c Release      # exe'yi Uygulama\ klasörüne yazar
dotnet run --project Tests/CoreTests -c Release # hata varsa çıkış kodu 1
sh docs/goruntu-al.sh                           # Git Bash
```

## Teknik

C# WPF, .NET Framework 4.8, AnyCPU, **NuGet paketi yok**; çıktı tek exe. Veri kaynakları, eşik kuralları ve ilan eşleştirme mantığı: [docs/TEKNIK.md](docs/TEKNIK.md)

## Sınırlar

- Exe imzasızdır; SmartScreen uyarısında "Ek bilgi" → "Yine de çalıştır" seçilir.
- Değerler bilgisayarın kendi bildirdikleridir; kötü niyetle değiştirilmiş disk ya da ekran kartı yazılımı saptanamaz.
- Yük altında ısınma, fan, hoparlör, kamera, Wi-Fi ve menteşe ayrıca kontrol edilmelidir.

## Lisans

[PolyForm Noncommercial 1.0.0](LICENSE): kişisel ve ticari olmayan kullanım, inceleme ve değiştirme serbesttir. **Ticari kullanım yasaktır**; ticari kullanım için izin almak gerekir.
