# Bilgisayardan bağımsız simülasyon kuyruğu

Güncel akış ve canlıya alma durumu `Desktop/README.md` dosyasındadır. Ana ekran tek sayfadır; isim/soyisim ve senaryo ayarlarıyla oluşturulan her kayıt kendi sürüşünü temsil eder.

Masaüstü → `bup_queue/create` → **bekliyor** → oyunun `claim` çağrısı → **oynaniyor** → yerel ölçüm ve kontrol noktaları → `finish` ile sonuç + **tamamlandi** atomik kaydı → oyunda yeniden bekleme.

Oyun doğrudan veritabanı API'sine bağlanır. Masaüstü başlatıcısı, hesap giriş ekranı, istasyon veya bilgisayar eşleştirme yoktur. Çift tıklamayla detaylı analiz açılır. Girişsiz ortak erişim 24.10.2026 tarihinde açık kullanıcı onayıyla canlıya uygulandı.
