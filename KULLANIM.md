# PC Ekspertiz: Kullanım

İkinci el bilgisayar alırken diski, donanımı, klavyeyi, ekranı ve pili yerinde kontrol eden tek dosyalık araç. Satıcının bilgisayarına hiçbir şey kurulmaz.

## Evde: USB belleği hazırlayın

1. `Uygulama\PCEkspertiz.exe` dosyasını USB belleğe kopyalayın. Başka dosya gerekmez.
2. İlandaki işlemci, ekran kartı, RAM ve disk bilgilerini yanınıza alın.

Windows 10 veya 11 gerekir (1903 ve sonrası; .NET Framework 4.8 bu sürümlerde hazır gelir).

## Satıcının yanında

1. USB belleği takın, `PCEkspertiz.exe` dosyasına çift tıklayın.
2. Windows yönetici izni sorar; **Evet** deyin. Hayır derseniz uygulama yine açılır ama bazı disk değerleri okunamaz. Uygulama imzasız olduğundan SmartScreen uyarısı çıkarsa "Ek bilgi", ardından "Yine de çalıştır" seçin.
3. Disk, donanım ve pil kendiliğinden okunur; genellikle birkaç saniye sürer.
4. **Donanım** bölümünde "İlanda yazan" kutularını doldurun. Uyan satırda ✓, uymayanda ✗, kesin karar verilemeyende sarı ! çıkar. Bilmediğiniz kutuyu boş bırakın.
   - İşlemci: `i7-7700HQ`, `i7 7700HQ`, `i7 7. nesil`, `Ryzen 5 5600H`, `i7-7700HQ 4 çekirdek`.
   - Ekran kartı: `GTX 1070`, `RTX3060`, `RTX-3060 6GB`, `MX 150`. Bellek yazarsanız o da karşılaştırılır.
   - RAM: `16`, `2x8 GB`, `16GB (2x8)`, `16 GB DDR4 3200`.
   - Disk: `512`, `512 GB SSD + 1 TB HDD`, `1TB NVMe M.2 PCIe 4.0 SSD`. Birimi (GB/TB) yazmak en güvenlisidir; yalnız `1`–`8` yazılırsa TB sayılır.
   - Bitişik, ayrık ya da tireli yazım fark etmez. "İşlemci", "çekirdek", GHz gibi ek sözler sonucu değiştirmez.
   - **! Dikkat**: ilanda modelin son harfleri eksik. Örneğin ilanda `i7-7700`, bilgisayarda i7-7700HQ; ya da ilanda `GTX 1070`, bilgisayarda GTX 1070 Ti. Bunlar farklı ürünlerdir; satıcıya sorun. Bilgisayar model numarasını bildirmediğinde de çıkabilir.
5. **Klavye** bölümünde "Testi başlat"a basın, her tuşa bir kez basıp bırakın. Tuş basılıyken mavi yanar, bırakılınca yeşil kalır.
   - Klavyede sayı bölümü varsa önce "Sayısal tuş takımı var" kutusunu işaretleyin.
   - F tuşları ses/parlaklık ayarlıyorsa Fn ile birlikte basın.
   - Bütün tuşlar basılınca test kendiliğinden biter. Erken bitirmek için "Testi bitir"e tıklayın ya da Esc'yi 2 saniye basılı tutun (fare veya touchpad bozuksa bu yol işe yarar). Esc'ye kısa basmak yalnız o tuşu test eder. Kalan tuşları "Klavyede yok" ya da "Çalışmıyor" diye işaretleyin.
6. **Ekran** bölümünde "Ölü piksel testini aç"a basın. Altı renk sırayla tam ekran gösterilir; her birinde farklı renkte kalan nokta arayın. Sonraki: tık, boşluk veya →. Önceki: ←. Çıkış: Esc. Çıkınca soruyu yanıtlayın.
7. "Raporu kaydet"e basın. Rapor USB belleğe `Rapor-<model>-<tarih>.html` adıyla yazılır ve tarayıcıda açılır.

## Göstergeler

| Durum | Anlamı |
|---|---|
| ✓ İyi | Sorun işareti yok |
| ! Dikkat | Pazarlıkta konuşulacak ya da yakından bakılacak bir şey var |
| ✗ Sorunlu | Ciddi sorun ya da ilana uymayan özellik |
| ○ Bekliyor | Sizin yapmanız gereken adım kaldı |
| – Veri yok | Değer okunamadı. **İyi demek değildir** |

Bir alanda **disk bildirmiyor** yazıyorsa araç diski okumuştur ama disk o değeri hiç vermiyordur (bazı SATA SSD'ler ömür yüzdesini ya da sektör sayaçlarını bildirmez; örnek: KIOXIA Exceria SATA). **okunamadı** ise okumanın yapılamadığını gösterir; çoğu zaman yönetici izni verilmemiştir.

### Eşikler

| Bölüm | İyi | Dikkat | Sorunlu |
|---|---|---|---|
| Disk sağlığı | %90 ve üstü | %70–89 | %70'in altı |
| Yeniden atanmış sektör | 0 | 1–100 | 100'den çok |
| Bekleyen sektör | 0 | 1–10 | 10'dan çok |
| Düzeltilemeyen sektör, NVMe veri hatası | 0 | 1 ve üstü | |
| NVMe kritik uyarı, SMART arıza sınırı | yok | | var |
| Pil kapasite kaybı | %20'nin altı | %20–40 | %40'ın üstü |
| Windows etkinleştirme | etkin | etkin değil | |
| İlan karşılaştırması | uyuyor | model eksik yazılmış ya da karşılaştırılamadı | uymuyor |

- **Çalışma süresi**: diskin açık kaldığı toplam saat. 8.760 saat, aralıksız bir yıl demektir; günde 8 saat kullanımda üç yıla denk gelir.
- **Ani kapanma**: diskin düzgün kapatılmadan elektriğinin kesilme sayısı. Bilgi içindir, karara katılmaz.
- **Pil kapasite kaybı**: 50.000 mWh ile üretilen pil bugün 25.000 mWh doluyorsa kayıp %50'dir.

## Bilmeniz gereken sınırlar

- HDD'ler ömür yüzdesi bildirmez; HDD'de sektör sayaçlarına bakın.
- SATA SSD'lerde "yazılan veri" yaklaşıktır, birimi üreticiye göre değişir. Birimi doğrulanamayan modellerde (Toshiba/KIOXIA SATA) yanlış rakam yerine "birimi belirsiz" yazılır; üreticinin kendi aracına bakın.
- USB ile bağlı diskler (kendi belleğiniz dahil) listelenir ama değerlendirilmez.
- Fn tuşu yazılımla algılanamaz, elle deneyin.
- Ctrl+Alt+Del klavye testinde engellenemez; bu üç tuşa ayrı ayrı basın.
- Araç ekran kartını yük altında sınamaz; ısınma, fan, hoparlör, kamera, Wi-Fi ve menteşeyi ayrıca kontrol edin.
- Değerler bilgisayarın kendi bildirdikleridir. Kötü niyetle değiştirilmiş disk ya da ekran kartı yazılımını araç saptayamaz.

## İz bırakır mı?

Uygulama kayıt defterine ya da AppData'ya yazmaz. Pil raporu gerekirse geçici klasörde bir dosya oluşturur ve hemen siler. Raporu tarayıcıda açmak tarayıcı geçmişinde bir satır bırakır. Windows'un kendi tuttuğu kayıtlar (son çalıştırılan programlar, takılan USB aygıtları) uygulamanın denetiminde değildir.
