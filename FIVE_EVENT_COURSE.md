# Güvenli Sürüş — Mahalle Turu

## Başlatma

Unity 2022.3.5f1 → `Assets/_Scenes/StartScene.unity` → Play → Sunucu Olarak Başlat.
`Güvenli Sürüş - 6 Olaylık Bölüm` deneyini, yerel katılımcı için Driver rolünü ve Flat
modunu seçip deneyi hazırlayın ve simülasyonu başlatın. Eski bir deneme açıksa önce
Play Mode'u durdurup yeniden başlatın. Bölüm tek yerel sürücü içindir.

## Rota ve olaylar

Yaklaşık **820 metrelik**, saat yönünde ilerleyen mahalle turudur. Üst caddeden başlar;
üst sağ viraj, doğu caddesi, alt sağ kavşak, alt cadde, alt sol taraftaki geniş sağ viraj
ve batı caddesi üzerinden varış alanına ulaşır. Virajlar mevcut yolun sağ şeridine
uygun yaylarla tanımlıdır; binaların/kaldırımların içinden geçen köşegenler kullanılmaz.
Yeni yol, zemin veya ayrı bir dünya oluşturulmaz.

| Sıra | Kaynak senaryo | Başlangıçtan yol mesafesi | Yer ve davranış |
| --- | --- | --- | --- |
| 1 | 1 — Koşullara uygun hız | 65 m | Üst caddede 50 levhası ve mevcut asfalt üzerine geçit boyası; geçide yaklaşma hızı |
| 2 | 3 — Yayaya yol verme | 248 m | Virajdan yaklaşık 63 metre sonraki doğu merkez geçidinde kontrollü yürüyüş |
| 3 | 5 — Telefon/dikkat | 400 m | Alt caddenin doğu kesiminde bildirim; en az 1,2 saniye sonra uygun yaklaşmada yaya geçişi |
| 4 | 7 — Görüş kısıtlaması | 493 m | Alt caddenin batı kesiminde yol kenarına park etmiş gerçek araç modelinin önünden çıkan yaya |
| 5 | 9 — Çocuk yaya | 687 m | Batı caddesinde iki park etmiş araç arasından çıkan küçük yaya |
| 6 | 6 — Gece ve buzlanmada güvenli sürüş | 732 m | Batı caddesinin devamında düşük görüşte yaya geçişi |

Altıncı olayda gece, kar ve 26 m sis görüş ayarı ve yol üzerinde kar örtüsü uygulanır. Yaya geçişi, sürücü geçide yaklaşık 20 m yaklaştığında başlar. Kış etabına giriş hızı, yaklaşma hızı, ilk fren, duruş ve tehlikeye tepki kaydedilir. Lastik tutuşu düşürülür ve oturum bitiminde geri yüklenir. Bu değer bir simülasyon ayarıdır; gerçek buzlu yol fren mesafesini kalibre etmez. Diğer olaylar arasındaki geri bildirim ve ilerleme koşulları kış etabına geçişte bekletme oluşturmaz.

Her yaya olayı `yaklaşma → tehlike → değerlendirme → sonraki kesim` akışıyla çalışır.
Yayanın hareketi yalnızca sürücü ilgili cadde üzerinde ve doğru yönde yaklaşırken
başlar. 45 metre içinde erken durup beklemek de yayayı harekete geçirir; kullanıcının
sırf tetiklemek için aracı tekrar ilerletmesi gerekmez. Çıkış mesafesi araç hızına ve olayın hazırlanma süresine bağlıdır; düşük hızda
çok erken, yüksek hızda gereksiz geç tetiklenmesi önlenir. Telefon bildirimi ve yaya
tehlikesi ayrı zamanlanır. P tuşu veya mesaj düğmesi telefon etkileşimini kaydeder.

Kamyonetler projedeki `Assets/Prefabs/Cars/CarsKoen/IndustrialTruck/Truck.prefab`
modelini kendi ölçü ve materyalleriyle kullanır. Kutu araç üretilmez. Yerleşimde modelin
gerçek boyu ve yayanın geçebileceği boşluk kullanılır. Karakter baştan itibaren vardır;
görüş kısıtlamasını aracın kendisi sağlar. Çocuk temsili mevcut yayanın %65 ölçeğidir;
özel çocuk modeli/koşu klibi yoktur. Yürüme animasyonunun hızı hareket hızı ve ölçeğe
uyarlanır.

## Navigasyon ve varış

Üst ortada büyük yön simgesi, hemen altında yol boyunca kalan metre gösterilir.
Viraja yaklaşma ve viraj içi yönlendirme ayrı hesaplanır. Rota ilerlemesi, 3 metrelik
bir noktayı tam yakalama zorunluluğu yerine yol çizgisine izdüşümle takip edilir.
Komşu sokağa geçmek gelecekteki bir rota kesimini atlatmaz.

Beşinci olaydan sonra sürücü sağdaki çizgili **VARIŞ** alanına yanaşır. Beş olayın
değerlendirmesi bitmeden bölüm tamamlanmaz. Varış merkezinin 2,5 metre yakınında,
kalan rota 3 metreden azken, 1 km/sa altında 2 saniye durulması gerekir. Ardından
araç kontrolü durdurulur ve sonuç ekranı açılır. Başarısız olaylar da kaydedilip sıraya
devam edilir; bölüm tamamlamak bütün olaylardan başarılı olmak anlamına gelmez.

## Değerlendirme

- Limit: 50 km/sa; 50,5 km/sa üzerindeki aktif olay süresi 0,5 saniyeden az olmalıdır.
- Karar hızı olaydan 20 metre önce kaydedilir. Hedefler sırayla 35, 35, 35, 30 ve
  25 km/sa'dır; bunlar prototip değerlendirme eşikleridir. Yaya için güvenle durup
  bekledikten sonra geçişe devam etmek de uygun yaklaşma sayılır (`yielded` kaydı).
- Yayaya yol verme, aracın ön tampon çizgisini gerçekten geçmesiyle kontrol edilir.
  Geçide yakın durup beklemek tek başına ihlal sayılmaz.
- Yayaya en yakın yatay merkez mesafesi, hareketler arası süpürme hesabıyla izlenir.
  2,2 metrenin altı tehlikeli yaklaşma; 1,35 metrenin altı temas göstergesidir.
- Araçla gerçek fiziksel yan temaslar da ilgili olayda kaydedilir.
- Frenleme/yavaşlama sonrası tepki süresi kaydedilir. Telefonu açmak yalnızca ilgili
  olayı başarısız yapar; telefon ölçümü göz takibi veya bilişsel dikkat ölçümü değildir.
- Başarısızlığın somut nedeni sonuç ekranında ve CSV'de gösterilir.

Bölüm süresi 15 dakika, etkin olay süresi 3 dakikadır. Rotadan 10 metreden fazla
uzaklaşıldığında dönüş uyarısı verilir; 30 saniye içinde dönülmezse bölüm tamamlanmamış
olarak sonlandırılır. Araç hızı sürüş sırasında otomatik ayarlanmaz.

## Kayıt ve doğrulama

Sonuçlar her olaydan sonra ve bitişte
`Application.persistentDataPath/ScenarioResults/FiveEventCourse_*.csv` içine yazılır.
Olay sonuçları, başarısızlık nedenleri, hız, limit üstü süre, karar hızı, tepki,
yakınlaşma/temas, telefon ve geçiş ihlalleri bulunur. Aynı dosyada 10 Hz hız/fren/rota/
aşama örnekleri saklanır. Eşikler araştırma kullanımından önce kalibre edilmelidir.

Unity menüsü: **BUP → Şehir Bölümü → Yerleşimi Önizle ve Kontrol Et**.
Bu araç MainScene'i açıp kaydedilmemiş bir önizleme oluşturur; sahne dosyasını kendisi
kaydetmez. Kontroller ve görüntüler `Logs/CityReview/` altına yazılır.

Otomatik kontroller:

- Rotada her 2 metrede yol yüzeyi ve kaldırıma/binalara girmeme kontrolü.
- Olay sırası, en az 90 metre ayrım ve sürekli rota izdüşümü.
- Park edilmiş araçların yayayı örtmesi ve yayanın kamyonların içinden geçmemesi.
- Her olay için sürücü bakışından yaklaşma/tehlike görüntüleri ve üstten rota görüntüsü.
- Play Mode: gerçek araç/avatar bileşenleriyle güvenli akışın 5/5 olayla bitmesi.
- Play Mode: telefon etkileşimi verildiğinde yalnızca telefon olayının başarısız olması.
- Play Mode: yaklaşık 38 metre önce durup bekleme, yaya geçtikten sonra ilerleme ve
  yol kenarında varışın 5/5 ile tamamlanması.

Play Mode test sürücüsü aracı rota üzerinde kontrollü olarak konumlandırır; bu test
olay akışını ve puanlamayı doğrular. Manuel direksiyon/fren hissi ve gerçek araç
fiziği için oyun içinde ayrıca sürüş yapılmalıdır. İlgili editör araçları
`FiveEventScenarioTools` ve `CityChapterPlayValidation` sınıflarındadır.


## Bitiş çizgisi
Son olaydan sonra sürüş şeridi üzerindeki siyah/beyaz damalı çizgiye ilerlenir.
Üstündeki BİTİŞ kemeri uzaktan varış noktasını gösterir. Ön tampon çizgiyi sürüş
yönünde geçtiği anda görev tamamlanır; sağa yanaşma veya iki saniye durma şartı yoktur.
Son yol parçası park cebine sapmadan şeritte düz devam eder. Çizginin yanından veya
ters yönden geçmek tamamlanma sayılmaz; beş olay bitmeden görev kapanmaz.
Geçiş iki kare arasındaki hareket boyunca denetlenir, yüksek hızda çizgi atlanmaz.
Bitiş dekorunun çarpışma engeli yoktur. Tamamlanınca araç durdurulur, sonuçlar mevcut
kayıt akışına gönderilir. Doğrulama: BUP → Validate → Finish line.
