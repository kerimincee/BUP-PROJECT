# Logitech G29

Yeni oyun paketi: Builds/Simulator/Bup.Simulator.exe (klasörün tamamı gereklidir).

## Başlangıç ayarı

1. Logitech yazılımında oyun exe dosyası için kullanılan profilde dönüş aralığını 900°, hassasiyeti 50 yapın. Bunlar başlangıç ayarlarıdır; oyun bunları sürücüye otomatik yazmaz.
2. Oyun sürüşünde F8 ile G29 ayarlarını açın. Oyun dönüş aralığı da 900° olmalıdır.
3. Tepki çarpanı 1,00, merkez ölü bölgesi %2 ile başlayın. Önerilen ayarlara dön düğmesi bu değerleri yükler.
4. Önce dururken, sonra düşük hızda sağ/sol yönü ve ekran direksiyonunun fiziksel dönüşle eşleşmesini kontrol edin. Gerekirse ters çevir seçeneğini kullanın.
5. Daha az araç tepkisi için çarpanı azaltın; daha fazla tepki için artırın. Bu çarpan yol tekerleklerini etkiler; ekrandaki direksiyon fiziksel açıya göre çizilir. 1,00 dışındaki değerler direksiyon oranını değiştirir.
6. Kaydet ve kapat düğmesi ayarları bu bilgisayarda kalıcı saklar. Ayarlar hareket ederken değiştirilemez. VR kullanılıyorsa bu masaüstü ayar paneli gözlüğü takmadan/çıkarıp kullanılmalıdır.

## Fiziksel sertlik

Oyunda G29 motoruna force feedback komutu gönderen bir entegrasyon yoktur. Fiziksel
merkezleme direnci Logitech yazılımından gelir. Merkezleme yayını kapatıp veya düşük
bir değerle başlayıp rahatlığınıza göre artırabilirsiniz. Bu ayar oyun içindeki
hassasiyet çarpanından farklıdır.

## Uygulama

G29 cihaz adından otomatik bulunur; ilk sekiz joystick yuvasındaki ilk eksen ayrı,
sıfır ölü bölgeli girişlerden okunur. Ardından oyun kendi %2 ölü bölgesini ve doğrusal
ölçeklemesini uygular. Eski Horizontal eksenindeki %19 ölü bölge ve araç eğrisi bu
profilde kullanılmaz. G29 yoksa klavye/diğer kontrolün mevcut yolu korunur. G29
bağlıyken standart kontrol kullanmak için F8 panelindeki profili kapatın.

900° ayarında görsel direksiyon ±450°, yol tekerleği mevcut araçtaki ±30° sınırında
çalışır. Görsel ve fiziksel direksiyonun eşleşmesi için Logitech tarafındaki aralık
ve hassasiyetin de uygun olması gerekir. Bu sürüm direksiyon girişini düzenler;
pedal/vites eşlemelerini değiştirmez.

Doğrulama: BUP → Validate → G29 steering. Fiziksel G29 ile eşleme ve sürüş hissi ayrıca
kontrol edilmelidir.

Logitech kaynakları:
- https://support.logi.com/hc/en-001/articles/360023349273-Adjust-sensitivity-on-the-G29-and-G920-racing-wheels-with-Logitech-Gaming-Software
- https://support.logi.com/hc/en-ph/articles/15583220063255-The-force-feedback-on-my-wheel-has-changed-and-I-can-no-longer-use-the-center-spring-force-setting-in-G-HUB-to-adjust-the-strength


## Direksiyondaki düğmelere görev atama

F9 ekranında işlem satırındaki Değiştir/Ata düğmesini seçip G29 üzerindeki istediğiniz
düğmeye basın. Atamalar bu bilgisayarda saklanır; oyun tekrar açılınca yüklenir.
Desteklenen işlemler: sol/sağ sinyal, sinyal kapatma, ileri/geri yön seçimi, telefon,
yaya modunda mesaja yanıt. Sinyale tekrar basmak sinyali kapatır.

Aynı düğme iki işe atanamaz; yeni atama önceki işlemi boşa çıkarır. Atama ekranı
açıkken düğmeler oyun eylemi üretmez. Esc bekleyen atamayı iptal eder; F9 paneli
kapatır. Sil seçeneği yalnızca G29 atamasını kaldırır, klavye kısayolu çalışmaya devam
eder. İlk sekiz joystick yuvasından G29 adına sahip cihaz seçilir; başka gamepad
bu düğmeleri tetiklemez. Düğme numaraları arayüzde 1'den başlar.

Varsayılanlar (Windows düğme sırası; fiziksel simge isimleri değildir):
- Sol sinyal: 6; sağ sinyal: 5; kapatma: 17.
- İleri: 7; geri: 8; telefon: 1; yaya mesaj yanıtı: 2.

İleri/geri düğmeleri otomatik aracın sürüş yönünü seçer; bu özellik 1–5 vites veya
debriyajlı H-vites desteği eklemez. Direksiyon setinin kulakçıkları düğme olarak
algılanıyorsa aynı ekrandan atanabilir. Harici vites kolunun eksen olarak gönderdiği
yuvalar bu düğme atayıcısının kapsamında değildir. VR panelinde telefonun atanan
düğmesi gösterilir; F9 ayar ekranı masaüstündedir.
