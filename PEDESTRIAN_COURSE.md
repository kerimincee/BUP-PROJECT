# Sürücü ve yaya simülasyonu

Masaüstünde **Simülasyon türü → Sürücü / Yaya** seçilir. Yaya seçilince yürüme hızı, hızlı aracın hızı ve kırmızı ışık süresi gösterilir. Katılımcı kaydı aynı kuyruğa eklenir; güncel Unity oyunu türüne uygun bölümü otomatik açar. Eski kayıtlar sürücü olarak yorumlanır. Eski oyunlar yaya kayıtlarını sahiplenmez; arkadaki sürücü kayıtlarını almaya devam edebilir.

## Yaya güzergâhı

Mevcut `MainScene` şehrinin kuzey caddesinde beş karşılaşma, kaldırımlarla birbirine bağlanır. Oyuncu birinci şahıs olarak yürür; sürücü deneyi ve sürücü aracı oluşturulmaz.

1. **Yaya ışığı:** Karşı kaldırımda kırmızı/yeşil yaya ışığı bulunur. Kırmızı süre yaklaşınca başlar. Yola ilk girişteki renk kaydedilir; sonradan yeşile dönmesi kırmızı girişini değiştirmez.
2. **Telefon:** Yaklaşınca sesli mesaj bildirimi gelir. Telefonu açmak isteğe bağlıdır. Geçiş sırasında telefonun açık olduğu süre kaydedilir; kaldırımda kullanıp yola girmeden kapatmak geçiş ihlali sayılmaz.
3. **Kamyon:** Kapalı kasalı sabit araç yaklaşan trafiği örter. Daha ilerideki geçiş hattı, kamyonun tanımlı ön kör nokta bölgesini dolaşmaya izin verir. Bu bölgeden kestirme geçiş ayrı hata olarak kaydedilir. Görüşün açıldığı noktada en az 0,5 saniye durma ve her yöne en az 0,25 saniye kamera çevirme ölçülür. Yaklaşan araçla çatışma şeridinde 3 saniyeden kısa süre aralığı risk sayılır.
4. **Hızlı araç:** Katılımcı yaklaşınca belirlenen hızdaki araç harekete geçer. Araç geçmeden yola/çatışma şeridine girme ve aracı bekleme ölçülür. Temas, katılımcı ve aracın gövdelerinin örtüşmesiyle; düşük kare hızında da süpürülen araç alanıyla kaydedilir.
5. **Gece ve karda güvenli geçiş:** Düşük görüşte farları açık araç yaklaşır. Aracın görünür olduğu an, araca doğru ilk kamera yönelimine kadar geçen süre, kaldırımda bekleme ve giriş anındaki zaman aralığı kaydedilir. Kamera yönelimi göz takibi değildir.

Olaylar konuma göre tetiklenir. Tamamlanan geçişten sonra sıradaki karşılaşma açılır. Son geçişten sonra varış işaretine yürünür; sonuç kaydedilir ve oyun beklemeye döner. **Esc** yarıda keser. Tamamlanmayan karşılaşma olumlu olarak puanlanmaz. 15 metreyi aşan rota uzaklığı veya 15 dakikalık süre aşımı oturumu keser.

## Kontroller

- **WASD:** Yürüme; **fare:** Baş/kamera yönü.
- **VR:** Baş yönünü gözlük takip eder; sol joystick bakılan yönde yürütür, sağ joystick her bırakıp itişte 30° döndürür. Joystick merkezinde %20 ölü bölge uygulanır. VR yürüyüşü fare kilidine bağlı değildir. Kamera yüksekliği 1,65 m sabittir; fiziksel oda içi yer değiştirme uygulanmaz.
- **P:** Oyun içi telefonu aç/kapat; **Boşluk:** Telefon açıkken mesaja yanıt ver.
- **Tab:** İmleci serbest bırak/kilitle. Odak kaybında imleç serbest bırakılır; devam düğmesiyle dönülür.
- **Esc:** Oturumu yarıda kes; **Enter:** Oturum sonunda bekleme ekranına dön.

## Rapor ve ölçüm sınırları

Yaya raporu sürücü raporundan ayrıdır. Beş karşılaşma için sonuç, bekleme, giriş ışığı, geçişte telefon süresi, görüş kontrolü, kör nokta bölgesine giriş, araç mesafesi/varış süresi, en küçük gövde aralığı, aracı bekleme ve temas gösterilir. Sonuçlar ile yürüyüş örnekleri ayrı CSV olarak dışa aktarılır.

Sol/sağ kontrol **kamera yönüdür**; göz bakışı veya tehlikenin fark edildiği ölçülmez. Telefon yalnızca oyun içindeki telefondur. Kamyonun ön bölgesi bu yerleşime özel geometrik bir modeldir; gerçek araçların bütün kör noktalarını temsil etmez. Süre/mesafe eşikleri uygulamanın değerlendirme kurallarıdır. Araç geçtiyse giriş anındaki varış süresi uygulanmaz olarak gösterilir. Araç hızı sabit ve rotası önceden tanımlıdır.

## Paketleme

- Masaüstü: `Desktop/Release-Pedestrian/Bup.Analytics.exe`.
- Masaüstü için Windows .NET 10 Desktop Runtime gerekir.
- Sürücü ve yaya destekli oyun: `Builds/Simulator-Pedestrian/Bup.Simulator.exe`. **Klasörün tamamı** taşınmalıdır.
- Yerel kuyruk SQL tanımı: `supabase/passwordless_queue.sql`; mevcut kurulum için `pedestrian_route_queue` migration'ı. Yeni masaüstü/oyunla birlikte kullanılmalıdır.
- Unity menüsünde **BUP → Yaya → Güzergâhı hazırla ve doğrula**, araç referanslarını taşıyan `Resources/PedestrianCourse.prefab` dosyasını üretir. Ardından **BUP → Build → Windows sürücü ve yaya paketi** derlenir.

Mevcut JSON sonuç sözleşmesi (`schema_version=1`) korunur. Yaya kayıtlarında `scenario_code=pedestrian_route_v1`, ayarlarda `simulation_type=pedestrian`, olaylarda isteğe bağlı `pedestrian` ölçümleri bulunur. Sürücü kayıtlarına yaya puanlaması uygulanmaz.

28.10.2026 tarihinde `pedestrian_route_queue` migration'ı `bup-simulator` canlı veritabanına uygulandı. Eski sürücü ve yeni yaya sahiplenme, sonuç saklama ve yarıda kesilme, geçici bir çalışma alanında tek transaction içinde doğrulandı; test kayıtları rollback ile kaldırıldı. Mevcut kayıtlar korunur. Güvenlik danışmanı önceki iki bilgi notunu bildirdi: doğrudan tablo erişimi kapalı olan özel kuyruk tablolarında RLS açık ve politika yok; bu erişim yalnızca çalışma alanı anahtarını denetleyen mevcut RPC üzerinden sağlanır.

## Doğrulama komutları

`dotnet run --project Desktop/Tests/PedestrianReports/PedestrianReports.csproj -c Release`

`node supabase/tests/passwordless_queue.mjs`

Unity batch testleri: `PedestrianCourseTools.BuildAndValidate` ve `PedestrianQueuePlayValidation.Run` (ikincisi `--bup-cloud` ile). Kuyruk testinde HTTP taklit edilir; gerçek katılımcı oluşturulmaz. Şehir geometrisi, gerçek CharacterController yürüyüşü, dört karşılaşma, kayıtların tekrar gönderimi ve yarıda kesilme doğrulanır. Görsel/ölçüm çıktıları `Logs/PedestrianReview/` altında bulunur.
