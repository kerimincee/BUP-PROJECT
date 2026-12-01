# Güncel girişsiz kuyruk — etkin

24.10.2026 tarihinde kullanıcının açık onayıyla `20261024085141_passwordless_simulation_queue` canlıya uygulandı. Paketlerdeki ortak çalışma alanı anahtarının SHA-256 hash'i tanımlandı; giriş ekranı veya istasyon eşleştirme gerekmez. SQL kaynağı `migrations/20261024085141_passwordless_simulation_queue.sql` dosyasındadır; canlıda tekrar çalıştırmayın.

Yeni masaüstü `private.simulation_workspaces` ve `private.simulation_queue` tablolarını `public.bup_queue` üzerinden kullanır. Doğrudan tablo erişimi anonim ve authenticated rollerine kapalıdır. Public fonksiyon security invoker, anahtarı doğrulayan private fonksiyon security definer + boş search_path kullanır. Ortak anahtarı taşıyan kopyalar aynı katılımcı ve sonuç kayıtlarına erişir. Anahtarın kendisi SQL'e veya Git'e yazılmaz.

Yerel PostgreSQL testleri `tests/passwordless_queue.mjs`, canlı HTTPS kontrolü `Desktop/Tests/LiveQueue` içindedir. Gerçek API testi sentetik verilerle ayrı çalışma alanında yapılır; bu test alanı ve kayıtları doğrulamadan sonra kaldırılır.

Security Advisor yalnızca private tablolarda politika bulunmaması hakkında iki bilgi notu verdi. Bu tablolarda doğrudan erişimin bütünüyle kapalı olması tasarım gereğidir; genel okuma/yazma politikası eklenmedi.

---

# BUP Supabase

Proje: **bup-simulator**, ref `xswiifzvgyncdtwaapvj`, bölge `eu-west-1`.
API: `https://xswiifzvgyncdtwaapvj.supabase.co`.

## Kurulu bileşenler

Üç migration canlı projeye uygulandı. Yerel dosya sürümleri, Supabase migration geçmişiyle aynıdır. Bu dosyaları SQL Editor'da tekrar çalıştırmayın.

| Tablo | Amaç |
| --- | --- |
| participants | Operatöre ait katılımcı bilgileri; cihaz hesaplarına kapalı |
| experiments | Deney adı, mevcut oyun senaryosu ve ayarlar |
| stations | Oyun bilgisayarı, ayrı cihaz hesabı, heartbeat ve desteklenen senaryolar |
| experiment_sessions | Katılımcı/deney/cihaz ilişkisi; ayarların değişmez kopyası ve çalışma durumu |
| station_commands | Hedef cihazın kalıcı, süreli başlatma komutları |
| telemetry_batches | Oturum/sıra numarasıyla bölünmüş telemetri |
| event_results | Oturum/sıra numarasıyla olay sonuçları |
| driving_sessions | İlk yerel kayıt formatının tamamlanmış JSON belgeleri; mevcut okuma/yazma çekirdeği için |

Tüm tablolarda RLS açık; anonim tablo erişimi yok. Operatör yalnızca kendi kayıtlarını görür. Cihaz hesabı sadece eşleştirildiği istasyon ve oturumları görür; katılımcı adı/notları bu hesaba açılmaz. Masaüstü uygulamasındaki Bilgisayarlar ekranı, cihaz hesabının kullanıcı kimliğini `stations.device_user_id` ile eşleştirir.

## RPC sözleşmesi

REST: `POST /rest/v1/rpc/<function_name>`. `apikey` başlığı publishable key, `Authorization: Bearer ...` başlığı Supabase Auth kullanıcı access token'ıdır. Dashboard hesabı, uygulama için gereken Auth kullanıcı hesabıyla aynı şey değildir.

- **enqueue_experiment**: `p_session_id`, `p_participant_id`, `p_experiment_id`, `p_station_id`. Operatör hesabıyla çağrılır. İstasyonun son 30 saniye içinde heartbeat göndermiş ve ilgili senaryoyu destekliyor olması gerekir. Ayar kopyası ve 2 dakika geçerli launch komutu tek transaction'da oluşur. Aynı oturum kimliğiyle tekrar çağrı mevcut oturumu döndürür. İstasyon başına tek queued/preparing/running oturum olabilir.
- **station_heartbeat**: `p_station_id`, `p_build_version`, `p_scenarios`. Yalnızca o istasyona eşleştirilmiş cihaz hesabı çağırabilir.
- **claim_station_command**: `p_station_id`, `p_claim_token`. Cihaz hesabıyla çağrılır. Agent claim token'ını yerelde dayanıklı saklamalıdır; aynı token'la yeniden okuma aynı komutu döndürür. Başka token komutu alamaz. Sahiplenme oturumu preparing yapar. Süresi geçen komut çalıştırılmaz. Aktif claim'ler otomatik olarak başka agent'a devredilmez; çökme sonrası uzlaştırma agent uygulamasında yapılmalıdır.
- **report_station_session**: `p_session_id`, `p_claim_token`, `p_status`, `p_upload_status`, isteğe bağlı `p_reason`. Cihaz hesabı ve doğru claim token'ı gerekir. Çalışma durumu running/completed/failed/interrupted; aktarım durumu pending/syncing/complete olabilir. Tamamlanmış oturum tekrar running yapılamaz. Çalışma ve aktarım durumları ayrı tutulur. Running çağrısı Unity sahnesi/araç hazır olduğunda yapılmalıdır.

Bu RPC'lerin ayrıcalıklı uygulamaları dış API'ye açılmayan `private` şemasındadır. `public` giriş fonksiyonları security invoker'dır. Cihazların genel tablo UPDATE yetkisi yoktur. Telemetri ve olaylar append-only'dir; aynı sıra numaralı yeniden gönderimde `resolution=ignore-duplicates` kullanılmalıdır.

## Bağlantı bilgisi

`Desktop/Bup.Analytics/connection.example.json` gerçek proje URL'sini ve yalnızca publishable anahtarı içerir. Secret/service-role key kullanılmadı ve depoya yazılmadı. Parola ve kullanıcı token'ları bu dosyaya eklenmemelidir.

Geliştirme sırasında gerçek operatör Auth hesabı, cihaz hesabı, katılımcı, deney veya istasyon kaydı oluşturulmadı. Bunlar masaüstü uygulamasının ilk kurulumunda girilir. Hesap/token/parola sohbette istenmez. Ayrıntılar `Desktop/README.md` içindedir.

## Doğrulama

`tests/experiment_control.sql`, geçici sentetik kullanıcı ve kayıtları tek transaction içinde oluşturur; en sonunda ROLLBACK yapar. Testler canlı projede geçti:

- Farklı operatörün katılımcı/deney/istasyon/oturum/telemetriyi görememesi.
- Cihazın kişisel katılımcı bilgilerini görememesi.
- Çevrimdışı istasyonun reddi, deney snapshot'ının korunması ve tek aktif oturum kısıtı.
- Yinelenen enqueue/claim istekleri ve ikinci claim token'ının reddi.
- Atanmış cihazdan telemetri yazımı; başka operatörden yazımın reddi.
- Preparing → running → completed akışı, tamamlanan oturumun tekrar başlatılamaması.
- Hatalı claim token'ı ve anonim erişimin reddi.

Test sonrası tüm veri tablolarının boş olduğu doğrulandı. Supabase Security Advisor bulgu döndürmedi. Realtime kanalları, canlı bir operatör–agent bağlantısı veya gerçek Unity build'inden buluta veri aktarımı henüz test edilmedi.
