# BUP • Simülasyonlar

## Sürücü ve yaya sürümü

Yeni paket `Desktop/Release-Pedestrian/Bup.Analytics.exe` ile `Builds/Simulator-Pedestrian/Bup.Simulator.exe` dosyalarıdır. Masaüstünde **Simülasyon türü → Sürücü / Yaya** seçilir. Yaya seçilince tek güzergâhta yaya ışığı, telefon, kamyon ve hızlı araç karşılaşmaları başlar; sonuçlar ayrı yaya analizinde gösterilir. Kurulum, kontroller ve ölçüm kuralları: [Yaya güzergâhı](../PEDESTRIAN_COURSE.md).

## Güncel kullanım

Masaüstünde tek sayfa vardır. E-posta/parola, bilgisayar eşleştirme veya istasyon seçimi yoktur.

1. `Release/Bup.Analytics.exe` dosyasını açın.
2. Sağdaki formda **isim, soyisim**, aynı/karşı yöndeki araç sayısı, araçların hızı ve sürücü hız sınırını girin.
3. **Simülasyon oluştur** düğmesi kaydı **Bekliyor** durumuyla kuyruğa ekler. Ayrı bir Başlat düğmesi yoktur.
4. Herhangi bir bilgisayarda `Builds/Simulator/Bup.Simulator.exe` normal olarak açılır. Oyun veritabanını doğrudan dinler; masaüstü uygulamasının o bilgisayarda çalışması gerekmez.
5. İlk müsait oyun bekleyen kaydı atomik olarak alır; kayıt **Oynanıyor** olur. Ayarlar oyunda uygulanır ve sürüş başlar.
6. Oyun bitince ölçümleri aynı kayda gönderir. Sonuç belgesi ile **Tamamlandı** durumu tek veritabanı işleminde kaydedilir. Oyun yeniden bekleme ekranına döner.
7. Masaüstündeki liste 3 saniyede bir yenilenir. Bir satıra **çift tıklayınca** ayrı analiz penceresi açılır: hız ve gaz/fren grafikleri, hız aşımı, sert fren, telefon/temas sayıları, olay değerlendirmeleri, davranış zaman çizelgesi ve CSV dışa aktarımı.

Oyun yarıda kapanırsa **Yarıda kesildi** gösterilir. Yarıda kalan veya yüklenemeyen sonuçlar oyun bilgisayarında saklanır; oyun tekrar açıldığında aktarım denenir. Tamamlanmayan sürüş başarılı gösterilmez. Yeni deneme için yeni simülasyon oluşturulur; önceki sonucun üzerine yazılmaz.

## Paketler

`Desktop/BUP-Desktop.zip` masaüstü paketidir. Windows'ta .NET 10 Desktop Runtime gerekir. `Builds/Simulator` klasörünün **tamamı** oyun paketidir; sadece exe dosyasını taşımayın. Oyun için ek masaüstü başlatıcısı veya komut satırı parametresi gerekmez.

Masaüstü bağlantısı `queue.connection.json`, oyun bağlantısı build içine alınan `Assets/Resources/BupConnection.json` dosyasından gelir. Dosyalar bu kuruluma özel ortak çalışma alanı anahtarını ve publishable API key'i içerir; **service-role/admin anahtarı içermez**. Girişsiz ortak kullanım nedeniyle ortak anahtarı taşıyan kopyalar aynı katılımcı ve sonuç kayıtlarını kullanır. Bu bağlantı dosyaları Git'e eklenmez.

## Canlı veritabanı durumu

24.10.2026 tarihinde kullanıcı onayıyla girişsiz ortak erişim etkinleştirildi. `20261024085141_passwordless_simulation_queue` migration'ı canlıya uygulandı; masaüstü ve oyun paketindeki mevcut anahtarın SHA-256 hash'iyle çalışma alanı tanımlandı. Yeniden hesap açmak veya bilgisayar eşleştirmek gerekmez. Eski kayıtlar silinmedi.

Tablolar `private` şemasındadır; anonim rolün doğrudan tablo erişimi yoktur. Tek API olan `bup_queue` her çağrıda çalışma alanı anahtarının hash'ini denetler. İsim/soyisim oyuna gönderilmez; oyun yalnızca oturum kodu ve senaryo ayarlarını alır. Birden fazla oyun aynı bekleyen kaydı alamaz (`FOR UPDATE SKIP LOCKED`). Kaybolan ağ onaylarında oluşturma, sahiplenme ve sonuç gönderimi idempotenttir. Oyun çökünce kayıt başka bilgisayarda kendiliğinden tekrar oynatılmaz.

## Yerel kayıt ve sınırlar

Ölçüm yaklaşık 10 Hz, yerel kontrol noktası yaklaşık 5 saniyedir. Ağ kesilince sürüş yerelde devam eder; son veri gönderilene kadar tamamlandı gösterilmez. Oyun/OS çökmesinde son kontrol noktasından sonraki yaklaşık 5 saniye kaybolabilir. Oyun 5 dakika bağlantı vermezse kayıt kesildi olarak görünür; aynı oyunun geç ulaşan geçerli sonucu yine kendi kaydına işlenebilir.

Dosyalar Unity'nin `Application.persistentDataPath` dizinindeki `CloudSync/state.json` ve `CloudOutbox/<oturum>/` altında tutulur; otomatik silinmez. Aynı bilgisayarda iki oyun aynı yerel günlüğü kullanamaz. Bilgisayar kimliği veya eşleştirme zorunluluğu yoktur.

## Doğrulama

- Masaüstü: derleme ve tek sayfa görsel önizleme.
- `supabase/tests/passwordless_queue.mjs`: canlıdan bağımsız yerel PostgreSQL motorunda 18 kontrol; doğrudan tablo erişiminin reddi, yanlış/başka çalışma alanı anahtarı, tek sahiplenme, iki tüketici, oluşturma/sonuç tekrarları, veri ile durumun atomik kaydı, geçersiz ayarlar ve yarıda kesilme. `cd supabase/tests; npm ci; npm test`.
- Unity testi: `CloudQueuePlayValidation.Run` gerçek şehir/sürücü/telemetri kodunu yerel HTTP taklidiyle çalıştırır. Olay puanlaması ve iki fiziksel bilgisayarda gerçek ağ testi ayrı doğrulamalardır.

## Derleme

`dotnet publish Desktop/Bup.Analytics/Bup.Analytics.csproj -c Release -o Desktop/Release`

Unity menüsü: **BUP → Build → Windows bekleyen simülasyon**. Güncel bağlantı dosyası bulunmalıdır.

## Ayrıntılı sürüş ölçümleri (ölçüm sürümü 2)

Güncel masaüstü paketi `Desktop/Release-Detailed/Bup.Analytics.exe` dosyasındadır. Unity'deki oyun kodu yeniden derlenip yeni sürüş başlatılmalıdır. Önceki sonuçlar değişmez; eski sürüşlerde kaydedilmeyen mesafeler veya tepki durumları geriye dönük oluşturulmaz. Veritabanı schema_version=1 sözleşmesi korunur; JSON belgesine isteğe bağlı measurement_version=2, assessments ve olay ayrıntıları eklenmiştir.

- Sinyaller: sürüş yönüne bakan lambalar rota üzerinde durma çizgisine eşlenir. Aynı çizgideki lambalar birleştirilir; tutarsız renklerde otomatik doğru/hata puanı verilmez. Ön tamponun çizgiyi geçtiği anda yeşil geçiş doğru, kırmızı/kırmızı+sarı geçiş hata, sarı geçiş inceleme olarak kaydedilir. Kırmızıda çizgi öncesi duruş ayrı sayılır; yeşil geçişle başarı toplamı olarak toplanmaz.
- Fren/duruş: ışık yaklaşımı 80 m bölgesinde ilk fren yükselişinden (fren>0,1) ön tampon–çizgi mesafesi ölçülür. Bölgeye zaten frenli girilmişse ilk basış mesafesi bilinmiyor olarak kalır. Tampon mesafesi collider geometrisinden çıkarılır; geometri yoksa 2,4 m varsayımı raporda açıkça belirtilir. Durma eşiği 1 km/sa altı ve en az 0,5 saniyedir.
- Yaya geçidi: tanımlı geçit merkezinin boyuna ±1,3 m bandıyla aracın gövdesi örtüşürken durma kaydedilir. Olayın ilk fren/duruş mesafesi geçiş merkezine, ışık mesafesi durma çizgisine göredir; raporda hedef belirtilir.
- Sollama: öndeki aynı yön araç gözlenip karşı şeride çıkış gerçekleşirse girişim olarak kaydedilir. Karşıdan gelen araç aynı koridorda 30 m içindeyse veya tanımlı geçit/sinyalli kavşak 30 m içindeyse riskli olarak işaretlenir. Ek risk saptanmayan sollama bilgi olarak tutulur; bu eşikler trafik hukukunun bütün kuralları için hüküm değildir. Dönüş manevrası bölgeleri karşı şerit alarmından çıkarılır.
- Tepki: yayanın harekete başladığı andan ilk fren veya gözlenen yavaşlamaya kadar ölçülür. Ani tehlike içermeyen hız olayı uygulanmaz; henüz tetiklenmeyen olay, tepki verilmemesi ve önceden frenli/durmuş olma ayrı durumlardır. Temas kaynaklı yavaşlama tek başına sürücü tepkisi sayılmaz.
- Her olayın tüm hata bulguları ve olumlu davranışları ayrı gösterilir; tek bir neden diğerlerini gizlemez. Ayrıntılı kurallar ayrıca CSV dışa aktarılabilir. Kapsam dışındaki göz bakışı veya başka ölçülmeyen kurallar hakkında başarı/hata üretilmez.

Doğrulama: `DrivingAssessmentValidation.Run` sentetik Unity sahnesinde sinyal durumları, yinelenen/tutarsız lambalar, metre cinsinden fren/duruş mesafesi, geçitte durma, hız bölümleri ve riskli/bilgi amaçlı sollamayı doğrular. `Desktop/Tests/DrivingReports` gerçek tepki ölçerini, eski/yeni kayıt ayrımını, JSON metrik saklamayı ve CSV kaçışlarını kontrol eder. Bu kontroller iki fiziksel bilgisayarda tam sürüş doğrulamasının yerine geçmez.

## Analiz görselleştirmesi ve VR göstergeleri (14.11.2026)

- Yeni analiz paketi: `Desktop/Release-Analysis-VR/Bup.Analytics.exe`.
- Sürüş özetinde olay sonuçları, ortalama/en yüksek hız, hız aşımı süresi/oranı, sert fren, telefon/temas ve geçerli ölçüm süresi kartları bulunur. Oran, oturum süresine değil geçerli örnek aralıklarına bölünür. Eksik telemetri başarı sayılmaz.
- Grafikler zaman/değer eksenleri, hız sınırı ve olay işaretleri içerir. Olay noktasına gelince neden ve tepki açıklaması; grafik üzerine gelince en yakın örneğin zamanı, hızı, gaz/freni ve rota mesafesi gösterilir. Bir saniyeden uzun örnek boşlukları çizgiyle birleştirilmez.
- VR etkin olduğunda sürücü hız/sınır, dönüş yönü/mesafesi ve telefon mesajı kameraya bağlı world-space Canvas üzerinde gösterilir. Yaya bölümünde güzergâh mesajı ve telefon da aynı panel sistemini kullanır. Masaüstü arayüzü korunur; telefon için mevcut P ve yaya mesaj yanıtı için Boşluk tuşu kullanılır.
- Unity kaynak değişiklikleri eski oyun exe dosyalarına kendiliğinden geçmez. Yeni oyun derlemesi gereklidir. Fiziksel gözlükte iki göz, baş hareketi, panel okunabilirliği ve telefon bildirimi ayrıca kontrol edilmelidir.
