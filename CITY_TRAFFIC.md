# Otonom şehir trafiği

`FiveEventDrivingCourse` şehir bölümü başladığında mevcut Smart modelinden aynı yönde **12**, karşı yönde **8** olmak üzere toplam **20** trafik aracı hazırlar. Aynı yöndeki araçlar `CityDrivingRoute.Create`, karşı yöndekiler `CreateOncoming` güzergâhını kullanır. Sistem yalnızca yerel şehir bölümü içindir.

## Kullanım

StartScene üzerinden mevcut beş olaylı şehir bölümünü Driver rolünde başlatın. `FiveEventDrivingCourse` prefab'ındaki `FiveEventDrivingScenario` bileşeninde:

- `Traffic Vehicle Count`: aynı yöndeki araç sayısı; varsayılan 12, 0 bu yönü kapatır.
- `Oncoming Vehicle Count`: karşı yöndeki araç sayısı; varsayılan 8, 0 bu yönü kapatır. Her yön için güzergâh uzunluğuna göre en az 35 m başlangıç aralığı uygulanır.
- `Traffic Speed Kmh`: hedef hız, varsayılan 30 km/sa. Araçlar farklı seyir hızları kullanır ve virajlarda yavaşlar.
- `Traffic Vehicle Prefab`: mevcut Smart prefab'ının yalnızca görsel `Car N170814` alt nesnesi. Başka model kullanılırsa +Z yönüne bakmalı, metre ölçeğinde olmalıdır.

Araçlar fizik sorgularıyla önlerindeki araçları/engelleri algılar; senaryonun collider'ları kapalı yayalarını konumları üzerinden ayrıca kontrol eder. Kinematik Rigidbody ve kutu collider kullanır. Başlangıçta dolu konumlarda araçlar bekletilir. Açık güzergâhın sonunda sürücüden en az 70 m uzaktayken ve giriş boşsa başlangıca dönerler. Yakında bitişe ulaşan araç bekler. Sürücü trafik oluşturulurken güzergâhın başındaysa ilk 70 m'de araç oluşturulmaz.

Karşı yöndeki rota saat yönünün tersine kendi sağ şeridinde ilerler; iki şerit merkezi arasında yaklaşık 4.5 m vardır. Geniş virajlarda 53.25 m, doğu-alt kavşakta 14.5 m dış yarıçap kullanılır. Karşı trafik sürücünün varış cebine girmez. Her yönün trafik yöneticisi ışıkları kendi rota yönüne göre eşleştirir. Boş/güvenli konum bekleyen araçlar nedeniyle aynı anda görünen sayı hedef 20'nin altında olabilir.

Araçlar kendi yaklaşım yönündeki `CarTrafficLight.State` bilgisini izler. Kırmızı, kırmızı-sarı ve sarıda durur; yeşilde devam eder. Mevcut ışık prefab'ının yaklaşan sürücüye bakan ekseni yerel **+X**'tir. `CarTrafficLight.ApproachDirection` bu yönü dünya koordinatlarına çevirir; `StopLinePosition` ışığın 1.5 m yaklaşım tarafındaki durma düzlemini verir. Aracın ön tamponu bu düzlemden yaklaşık 1 m önce durur. Farklı model için `Approach Local Direction` ve `Stop Line Offset` Inspector'dan ayarlanabilir. Karşı yön ve dik yaklaşım ışıkları elenir. Ön tamponu durma düzlemini geçmiş araç kavşağı boşaltır. Son anda kırmızıya dönüşte durma düzlemini aşmamak için hareket adımı sınırlandırılır.

Bu sürümde kavşak önceliği, şerit değiştirme, sollama, tekerlek animasyonu ve ağ üzerinden trafik senkronizasyonu yoktur. Ön algılama temel takip sağlar; tüm çarpışmaları engelleyen bir planlayıcı değildir. Mevcut deney araçlarının ağ/log sistemine kaydedilmez.

## Kontrol

Unity menüsü: `BUP > Şehir Bölümü > Otonom Trafiği Kontrol Et`. Bu kontrol ayrı bir önizleme sahnesinde sekiz modelin oluşturulmasını, boyutlarını ve collider tabanının yol yüksekliğine hizasını kontrol eder. Ayrıca kırmızı/sarı durma mesafesini, yeşilde serbest bırakmayı, karşı ve dik yön ışıklarının elenmesini ve çizgiyi geçmiş araçların kavşağı boşaltmasını denetler; sürüş testi yerine geçmez.

Play Mode'da aynı şeritte aracın önüne geçerek frenlemeyi, yayaya yaklaşmayı, virajları ve bölüm bitişini ayrıca kontrol edin. Kırmızı ışıkta aracın kavşak öncesinde durduğunu, yeşile dönüşte hareket ettiğini, kuyruktaki araçların takip aralığını koruduğunu ve yan yolun kırmızısının yeşilde ilerleyen aracı durdurmadığını kontrol edin. Yoğun trafik mevcut beş olaylı deneyde sürüş zamanlamasını etkileyebilir; deney karşılaştırmalarında araç sayısını sabit tutun.

`CityTrafficSignalRegression.Run` ayrı bir batch Unity projesinde gerçek `LightSet`/`CarStreetLight` prefab'ları, MainScene'in gerçek Roads dönüşümü ve basit bir araç gövdesiyle fizik adımlarını çalıştırır. Doğu merkez kavşağında kırmızı, sarı, kırmızı-sarı boyunca çizginin aşılmamasını, duruşu, yeşilde yeniden kalkışı ve yan yol ışığı ayrımını doğrular. İzole proje `Logs/TrafficSignalProject`, başarılı test kaydı `Logs/TrafficSignalRegression.log` altındadır. Aynı test önceki +Z eşleştirmesiyle `RED / Infinity` hatasını üretir; kayıt `Logs/TrafficSignalRegressionBeforeFix.log` içindedir.

İki yön testi ayrıca karşı rotayı her 1 m'de örnekleyerek 4.5 m şerit ayrımını ve ters hareket yönünü, karşıdan gelen aracın kendi kırmızısında durup yeşilde kalkmasını ve 12+8 aracın hazırlanmasını kontrol eder. Başarılı kayıt: `Logs/TrafficBidirectionalRegression.log`. Bu izole test yol mesh'iyle temas kontrolü veya tam şehirde yoğun trafik testi değildir.


## Işıkta sürücü davranışları ve korna

- Her trafik aracının yeşilde kalkış tepkisi 0,55–1,4 saniye arasında değişir.
- Sürücülerin yaklaşık %35'i sabırsız profildedir. Kırmızıda beklemiş, yeşil yanmış,
  kendi aracı hâlâ yavaş/duruyor ve 10 m içinde aynı yönde araç bulunuyorsa yeşilin
  ilk anlarında bir kez kısa çift korna çalabilir. Kırmızı/sarı ışıkta korna tetiklenmez.
- Yayaya yol verirken, hareket başladıktan sonra veya uzun süreli kuyrukta korna
  tekrarlanmaz. Her yeşil döngüsünde en fazla bir girişim; tüm trafik için sesler
  arasında en az 3 gerçek saniye vardır. Oyuncudan 65 m uzaktaki kornalar çalınmaz.
- Ses araçtaki 3B AudioSource üzerinden gelir; araçlar arasında küçük ton farkı vardır.
  Kısa çift ton uygulama içinde üretilir; dış ses dosyası gerekmez.
- Korna trafik önceliğini veya sürücü değerlendirmesini değiştirmez. Çalınan kornalar
  sürüş davranış günlüğünde traffic_horn çevre olayı olarak tutulur.
- Unity menüsü: BUP → Validate → Traffic behaviour. Testler yeşil tepkisini, tek korna,
  yaya ve hareket halinde sessizlik, sakin sürücü ve farklı ışık ayrımını denetler.
