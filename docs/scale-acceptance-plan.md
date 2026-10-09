# Ölçek sınırları ve ertelenmiş kabul planı

2026-10-09, eğitim/portföy kararı: desteklenen yerel topoloji **tek API instance**,
tek SQL Server ve development istemcidir. Bu bir production/SLA veya ölçülmüş
performans garantisi değildir. Halka açık dağıtım ve ücretli servis eklenmedi.

## Kaynaktan görülen sınırlar

- SignalR bağlantı/online kayıtları process belleğindedir; backplane/distributed
  presence yoktur. İki instance'ta bir bağlantı diğerinde görünmez; sticky session
  tek başına cross-instance bildirim ve offline teslim doğruluğunu çözmez.
- Data Protection uygulama adı `Ayarla`; paylaşılan/korunan multi-instance key
  deposu yapılandırılmadı. Başka instance'ta e-posta challenge/MFA/konum proof
  çözümlemesi ortak anahtarlar olmadan garantili değildir.
- ASP.NET rate limiter process-local; instance çoğaltmak toplam limiti artırır.
  DB tabanlı hesap challenge/outbox kontrolleri bütün rate limitlerin dağıtık
  olduğu anlamına gelmez. Dağıtık admission kontrolü ayrıca gerekir.
- Hangfire SQL storage, outbox ve idempotency kontrolleri mevcuttur; çoklu worker
  yarışlarında exactly-once teslim iddiası yoktur. SMTP/push dış yan etkilerinin
  tekrar teslim ve provider hatası senaryoları ayrıca kabul edilmelidir.
- Medya SQL binary sağlayıcısı sınırlıdır; CDN yoktur. 2 MiB girdi, 6 galeri ve
  32 MiB tenant bütçesi eğitim kararlarıdır, yük altında kabul sonucu değildir.
- Cursor liste sorguları en fazla 101 lookahead satırı; istemci tek sayfada 30
  gösterir. Moderasyon yalnız sayfadaki hedefleri en fazla üç batch sorguyla
  çözer. Admin agregasyonları yalnız döndürülen tenant'lara daralır.
- Legacy array listeleri uyumluluk borcudur; discovery offset en çok 1000 sayfa.
  Şehir/ilçe computed Turkish sütunları indexlidir. `Contains`, puan/mesafe
  sıralaması ve count residual maliyet taşır; full-text/arama motoru kurulmadı.
- `openNow` aday işletme/saatlerini belleğe almaz; distinct zone ID listesi ve
  SQL inline TVF kullanır. IANA/.NET/Windows SQL zone verisinin aynı tutulması
  gerekir; yanlış zone fail-closed, DST gap sınırı kapalı, overlap erken offset.

## Kullanıcı onayından sonra yapılacak kabul

Bu turda aşağıdakiler **çalıştırılmaz**. Gerçek hesap DB'si yerine prefix'i
doğrulanan disposable SQL fixture ve sahte kişiler kullanılmalı; SMTP/push gerçek
alıcılara kapalı olmalı. Test sonrasında yalnız o fixture temizlenir.

1. Derlenmiş cursor/v1/client/privacy spesifikasyonlarını çalıştır. SQL GUID
   tie-breaker, NULL son mesaj, 30/31/100/101 satır, scope değişimi, iptal edilen
   isteğin yeni oturumu doldurmaması ve yetki kaybında özel satır gizleme.
2. Discovery: normal, kapalı, 24 saat, gece önceki gün, `[start,end)` özel kapanış,
   birleştirilmiş interval, DST gap/overlap, yarım saat offset, invalid zone;
   `Count/Order/Take` SQL kompozisyonu ve Turkish şehir/ilçe eşleşmesi. Domain/SQL
   tutarlılığını karşılaştır. SQL TVF/model değişince migration CI yeniden kabul.
3. API: legacy/v1 aynı rol/tenant/security/rate-limit, unsupported v2 404; gizli
   veri response'a sızmamalı. Cursor oynama hiçbir ek tenant erişimi vermemeli.
4. Query plan: SQL version/CPU/RAM/fixture büyüklüğü sabit kayıt altında. 1k/10k
   işletme, 10k/100k randevu, 1k/10k mesaj/review ile cold/warm plan, logical reads,
   duration ve returned rows karşılaştır. İlk ölçüm baseline; iyileşme ölçülmeden
   "daha hızlı" denmez. Deep offset ve legacy borcu ayrıca ölçülür.
5. Tek instance bağlantı/yük: 1/10/50 eşzamanlı istemci, 5 dakikalık ramp/steady
   çalışma, REST + SignalR reconnect/token rotation; p50/p95/p99, hata oranı,
   DB pool, bellek, outbox gecikmesi. Geçici hedef warm page p95 < 500 ms ve
   beklenmeyen 5xx < %1; eğitim cihazında baseline ile kalibre edilir. Bir ölçümün
   geçmesi güvenlik/doğruluk kabulü yerine geçmez.
6. Çoklu instance deneyi ancak yeni açık izin ve paylaşılan DP key/backplane/
   presence/distributed limit tasarımı sonrası. Cross-node refresh, mesaj, QR,
   suspend/revoke, worker duplicate, crash/retry ve kesinti. Mevcut yapı için
   çoklu instance destekli sonucu verilmez.
7. Web klavye/erişilebilirlik ve gerçek Android/iOS cihaz kabulü; üç platform
   export yalnız paket üretimini doğrular, native uygulama/cihaz doğrulaması değil.

## Ödeme/depozito/abonelik ürün kararı

Proje halka açılmadığından gerçek gelir modeli doğrulanmış değildir. Bu pakette
ödeme/depozito/abonelik **uygulanmaz**; sağlayıcı hesabı, kart bilgisi, tahsilat
ve ücretli altyapı yoktur. Gelecek kapsam değişikliğinde refund/dispute, currency,
vergi, mutabakat, webhook/idempotency ve gerçek iş modeli için ayrı karar gerekir.
