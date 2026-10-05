[![License: CC BY-NC 4.0](https://img.shields.io/badge/License-CC%20BY--NC%204.0-lightgrey.svg)](https://creativecommons.org/licenses/by-nc/4.0/)
# 🚀 Ayarla - B2B2C Randevu Pazar Yeri ve İşletme Yönetim Platformu

**Ayarla**, hizmet sektöründeki randevulu işletmeler (kuaförler, güzellik merkezleri, salonlar) ile son kullanıcıları tek bir ekosistemde buluşturan, yeni nesil bir SaaS pazar yeri (marketplace) platformudur. 

Geleneksel, katı randevu sistemlerinin aksine Ayarla; çalışanlara kendi hizmet sürelerini ve kotalarını belirleme otonomisi sunarken, işletme yöneticilerine gelişmiş ciro takibi ve personel mesai yönetimi sağlar.

## 🏗 Mimari ve Teknoloji Yığını

Proje, yüksek trafikli pazar yeri aramalarını ve işletme verilerinin güvenli tenant izolasyonunu birlikte sağlayan bir **modüler monolit** olarak geliştirilmektedir. Standart planların veri modeli; `dbo` platform tabloları ile `ops` şemasında zorunlu `TenantId` kullanılarak mantıksal olarak ayrılan operasyon tablolarından oluşur. Tenant-başına dinamik şema prototipi Faz 2'de kaldırılmıştır. Ayrıntılı karar ve geçiş planı [ADR 0001](docs/architecture/adr/0001-multi-tenancy-strategy.md) içinde kayıtlıdır.

* **Backend:** .NET 10 ASP.NET Core Web API
* **Mimari Yaklaşım:** Clean Architecture & N-Layer (Domain-Driven Design prensipleriyle)
* **Veritabanı:** SQL Server & Entity Framework Core (Code-First)
* **Frontend / Mobil:** React Native (Expo) - Tek kod tabanı ile Web, iOS ve Android.
* **Gerçek Zamanlı İletişim:** SignalR
* **Arka Plan İşleri:** Hangfire 1.8 ve SQL Server kalıcı job storage
* **Kimlik Doğrulama:** Custom JWT & Refresh Token (ASP.NET Identity kullanılmadan, esnek rol/tenant tabanlı yetkilendirme)
* **Kimlik Tanımlayıcılar:** Zaman sıralı UUIDv7 (`Guid.CreateVersion7`)

## ✨ Çekirdek Özellikler

* **Güvenilir Tenant Bağlamı:** Tenant sınırı istek gövdesinden veya route değerinden değil, doğrulanmış JWT içindeki `tenant_id` claim'inden türetilir.
* **HMAC Tabanlı Dinamik QR Mesai Sistemi:** Personel giriş/çıkış loglarını manipülasyondan koruyan, 30 saniyede bir imzalı token ile yenilenen SignalR destekli QR okuma sistemi.
* **Gelişmiş Çakışma Yönetimi:** Yüksek eşzamanlılıklı (High Concurrency) randevu taleplerinde çakışmaları önleyen kilit (lock) algoritmaları.
* **Çalışan Otonomisi:** Personelin kendi slotlarını, molalarını ve hizmet sürelerini belirleyip yönetici onayına sunabildiği esnek takvim yapısı.

## Local Development Configuration

Secrets are intentionally excluded from tracked configuration files. Configure local values with [.NET User Secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets):

```bash
dotnet user-secrets set --project Ayarla.WebAPI "ConnectionStrings:DefaultConnection" "<your-local-sql-server-connection-string>"
dotnet user-secrets set --project Ayarla.WebAPI "JwtSettings:SecretKey" "<a-random-secret-of-at-least-32-bytes>"
dotnet user-secrets set --project Ayarla.WebAPI "AttendanceQr:SigningKey" "<a-separate-random-secret-of-at-least-32-bytes>"
```

For deployed environments, use the platform's secret manager or environment variables:

- `ConnectionStrings__DefaultConnection`
- `JwtSettings__SecretKey`
- `AttendanceQr__SigningKey`

Credentials that have ever been committed to source control must be treated as compromised and rotated before reuse.

## Phase 1 Identity Foundation

Faz 1 kimlik modeli bir kullanıcının platform genelinde ve farklı tenant'larda birden fazla role sahip olmasını destekler. `Customer` ve `SuperAdmin` platform rolleridir; `BusinessOwner` ve `Employee` rolleri bir tenant üyeliği gerektirir. Bu ayrım hem domain kuralları hem de SQL constraint ve benzersiz indeksleriyle korunur.

Kimlik uçları:

- `POST /api/auth/register`: müşteri hesabı ve ilk access/refresh oturumunu oluşturur.
- `POST /api/business/register`: yeni veya mevcut müşteri hesabı için işletme ve `BusinessOwner` üyeliği oluşturur.
- `POST /api/auth/login`: isteğe bağlı `tenantId` seçimini üyelik üzerinden doğrular.
- `POST /api/auth/select-tenant`: doğrulanmış kullanıcı için yeni tenant oturumu oluşturur.
- `POST /api/auth/refresh`: istemcinin kalıcı `refreshAttemptId` değeriyle refresh token'ı tek kullanımlık olarak döndürür. Aynı token ve attempt ile güvenli retry aynı rotation sonucunu üretir; farklı bir attempt ile token reuse algılanırsa tüm token ailesi kapatılır.
- `POST /api/auth/revoke`: refresh oturumunu sonlandırır; bilinmeyen token'larda da güvenli biçimde aynı sonucu döndürür.

Access token'lar kısa ömürlüdür ve yalnızca kullanıcı, rol ve güvenilir tenant claim'lerini taşır. Ham refresh token yalnızca istemciye döner; veritabanında SHA-256 özeti saklanır. Rotation işlemi SQL Server `rowversion`, idempotent attempt kimliği ve atomik token-family revoke ile eşzamanlı refresh/çıkış yarışlarına karşı korunur. Anonim kimlik uçları IP bazlı istek sınırına tabidir.

## Phase 2 Business and Booking Core

Faz 2, işletme operasyonlarını ortak `ops` şemasına taşıyarak çalışan üyeliği, hizmet onayı, çalışma takvimi ve eşzamanlılığa güvenli rezervasyon akışını tamamlar.

- İşletme yöneticisi `POST /api/Employee` ile daha önce kayıt olmuş bir Ayarla kullanıcısını e-posta adresinden çalışan profiline bağlar. İşlem aynı tenant için `Employee` rolünü atomik olarak ekler; çalışan mevcut kimlik uçlarından giriş yapar.
- Çalışan `POST /api/EmployeeService/proposals` ile hizmet süresi ve buffer önerir. İşletme yöneticisi öneriyi onaylar veya gerekçeyle reddeder; yalnızca onaylı hizmetler rezervasyona açılır.
- İşletme yöneticisi `/api/employee-schedules` uçlarından tarih ve yerel saat bazlı çalışma aralıklarını yönetir. Çakışan aralıklar reddedilir.
- `GET /api/Appointment/available-slots` işletmenin saat dilimini kullanarak uygun saatleri hesaplar ve UTC zaman damgaları döndürür.
- Müşteri `POST /api/Appointment/book` ile UTC offset'i içeren başlangıç zamanı ve zorunlu, istemci üretimli `BookingRequestId` gönderir. Aynı müşteri ve anahtarla aynı payload yeniden gönderildiğinde mevcut randevu döner; farklı payload `409 Conflict` üretir.
- Rezervasyon oluşturma, müşteri, işletme ve çalışan satırlarını bu sırayla transaction süresince kilitler; işletme saatlerini, çalışan slotunu ve müşterinin tenant'lar arası aktif randevu çakışmalarını kilit içinde yeniden doğrular. Aynı çalışan veya müşteriye ait çakışan isteklerden yalnızca biri kaydedilir.
- Randevu durumları domain state machine üzerinden `Pending → Approved/Canceled`, `Approved → CheckedIn/Canceled/NoShow`, `CheckedIn → InProgress/Canceled` ve `InProgress → Completed` geçişleriyle sınırlandırılır. Zamansal kurallar erken hizmet başlangıcını/tamamlamayı engeller; `NoShow` yalnız `EndAtUtc + grace` sonrasında uygulanır. Her başarılı geçiş aktör, neden ve UTC zamanıyla değişmez geçmişe yazılır.

İşletmenin saat dilimi sunucu tarafında doğrulanmış konumdan belirlenir. Veritabanındaki randevu zamanları UTC olarak tutulur ve materialize edilir. Uç sözleşmeleri ve çalışma örnekleri [Faz 2 rezervasyon dokümanında](docs/phase-2-booking-core.md) açıklanmıştır.

## Phase 3 Marketplace and Location Discovery

Faz 3, ortak `dbo.Businesses` kataloğunu konum tabanlı müşteri keşfi ile rezervasyon çekirdeği arasında güvenli bir geçiş katmanına dönüştürür.

- İşletme konumları SQL Server `geography` ve SRID 4326 ile saklanır. Spatial index, yarıçap sorgularını destekler; Faz 2 koordinat ve puan verileri migration sırasında korunur.
- `GET /api/Discovery/businesses`; metin, kategori, şehir, ilçe, yarıçap ve “şu an açık” filtrelerini; mesafe, puan ve ad sıralamasını; kararlı sayfalamayı destekler.
- `GET /api/Discovery/businesses/{businessId}` işletme vitrini, haftalık çalışma saatleri, aktif çalışanlar ve yalnızca onaylı hizmetleri döndürür.
- İşletme yöneticisi `PUT /api/business/opening-hours` ile yedi günlük programı atomik olarak günceller. Normal, kapalı, 24 saat açık ve gece yarısını aşan çalışma aralıkları desteklenir.
- Public rezervasyon, uygunluk ve yorum sözleşmeleri iç tenant kimliğini açığa çıkarmaz. İstemci `BusinessId` gönderir; API güvenilir `TenantId` değerini katalogdan çözüp tüm operasyon sorgularına açık tenant koşulları ekler.
- Tamamlanmış randevudan sonra yazılan yorum ile işletmenin `AverageRating` ve `ReviewCount` özeti aynı transaction içinde güncellenir. İlgili tenant'ta aktif owner veya employee üyeliği bulunan kullanıcıların yorum girişimi reddedilir; kullanıcının yorum metnini içermeyen sabit kod ve özetli security audit event olarak kaydedilir.
- Anonim keşif, uygunluk ve yorum okuma uçları IP bazlı discovery rate limit'ine tabidir.

Arama parametreleri, çalışma saati semantiği, tenant sınırı ve test yaklaşımı [Faz 3 marketplace dokümanında](docs/phase-3-marketplace.md) açıklanmıştır.

## Phase 4 Realtime Operations

Faz 4, gerçek zamanlı işletme operasyonları ile dayanıklı arka plan işlerini tamamlar.

- İşletme sahibi `/hubs/attendance-qr` üzerinden UTC 30 saniye sınırlarına hizalı, kısa ömürlü HMAC-SHA256 QR token'ları alır. Çalışan `POST /api/attendance/scan` ile check-in/check-out yapar; aynı token'ın çalışan tarafından yeniden kullanımı ve eşzamanlı çift tarama SQL Server kilidi ile engellenir.
- İşletme sahibi ve çalışanlar vardiya raporlarına yalnız güvenilir JWT tenant bağlamıyla erişir. `ops.AttendanceShifts` aynı çalışan için yalnız bir açık vardiyaya izin verir.
- Müşteri `BusinessId` ile konuşma başlatır. `/hubs/chat` ve `/api/chat` akışları her katılım/mesaj işleminde güncel müşteri veya tenant üyeliğini veritabanından yeniden doğrular.
- Chat mesajları `ClientMessageId` ile idempotent'tir; reconnect/retry aynı mesajı ikinci kez yazmaz. Geçmiş kararlı cursor/sayfa sınırıyla okunur.
- Rezervasyon transaction'ı uygun olduğunda 1 gün ve 2 saat önceki reminder intent kayıtlarını oluşturur. Pending intent'ler schedule veya deliver edilmez; onay scheduling'i açar ve delivery yalnız aktif `Approved` randevuda gerçekleşir. Hangfire işleri SQL Server `jobs` şemasında saklanır ve 5 dakikalık reconciler eksik schedule kayıtlarını onarır.
- Reminder teslimi retry/idempotency state machine'iyle korunur. Randevu artık aktif `Approved` değilse veya işletme aktif değilse teslim edilmemiş reminder `Suppressed` olur; dispatcher teslim anında bu koşulları yeniden doğrular. Mevcut çalışan adaptör SignalR in-app teslimidir; SMS, APNs veya FCM sağlayıcısı `IReminderNotificationGateway` üzerinden credentials ile ayrıca bağlanabilir.
- Hangfire dashboard yalnız `SuperAdmin` policy'siyle `/ops/jobs` altında açılır.

Hub event'leri, REST sözleşmeleri, token güvenliği ve background-job işletim modeli [Faz 4 realtime operations dokümanında](docs/phase-4-realtime-operations.md) açıklanmıştır.

## Phase 5 Universal Expo Client

Faz 5, `apps/ayarla-client` altında Expo SDK 57 ve Expo Router ile tek kod tabanından Web, Android ve iOS istemcilerini tamamlar.

- Müşteri; GPS destekli keşif, işletme/hizmet detayı, uygun saat seçimi, rezervasyon, iptal, değerlendirme, mesaj ve hatırlatma geçmişini kullanır.
- Çalışan; günlük programını görür, kamerayla dinamik QR okutur, mesai kayıtlarını izler, hizmet önerir ve müşterilerle mesajlaşır.
- İşletme yöneticisi; analitik ve randevu durumlarını, çalışan/takvim/hizmet operasyonlarını, canlı QR ekranını, çalışma saatlerini ve mesai raporunu yönetir.
- Süper Admin; gerçek platform ve işletme hacmini salt okunur gözlemler. Tüm işletmeler aynı ücretsiz özellik setini kullanır; abonelik, ödeme ve komisyon altyapısı bulunmaz.
- SignalR sohbet, QR ve reminder bağlantıları otomatik reconnect ve REST fallback ile çalışır. Refresh token Android/iOS'ta SecureStore'da; web'de HttpOnly cookie desteği gelene kadar yalnız bellekte tutulur.
- EAS `development`, `preview`, `preview-simulator` ve `production` profilleri hazırdır. Preview Android profili doğrudan kurulabilen APK üretir; iOS fiziksel dağıtımı Apple Developer credentials gerektirir.

Kurulum, cihaz bağlantısı, build profilleri ve bilinen bildirim sınırı [Faz 5 istemci dokümanında](docs/phase-5-universal-client.md) açıklanmıştır.

## Phase 6 Free Operations and Trust

Faz 6, ücretli plan ayrımı olmadan tüm işletmelere aynı operasyon araçlarını sunar ve günlük kullanım akışlarını güvenilir hale getirir.

- Abonelik planı alanları domain, veritabanı, API ve istemciden kaldırılmıştır; sistem tek ve ücretsiz özellik setiyle çalışır.
- Çalışan-hizmet bazlı günlük veya sabah/öğleden sonra kotaları, müşteri bekleme sırası ve tahmini bekleme süresi desteklenir.
- Yetkili çalışan ya da işletme sahibi sıradaki müşteriyi çağırır; hizmeti başlatır ve tamamlar. Geçersiz durum geçişleri domain kurallarıyla reddedilir.
- Canlı sıraya katılım işletme saatleri, çalışanın tarihli programı ve günlük/sabah/öğleden sonra politika aralığının ortak penceresiyle doğrulanır. Çalışan başına bütün hizmetlerde yalnız bir `Called`/`Serving` kaydı olabilir. Tekrar çağırma, sıranın sonuna alma ve gelmedi kapatma aksiyonları desteklenir; çağrı zaman aşımı ve dönem kapanışı her dakika Hangfire tarafından, ayrıca okuma/aksiyon sırasında uzlaştırılır. Devam eden hizmet kapanıştan sonra korunur ve tamamlanabilir. Ayrıntılar [canlı sıra yaşam döngüsü belgesindedir](docs/queue-lifecycle.md).
- Android cihaz kayıtları Expo push token ile saklanır. Randevu ve sıra olayları kalıcı uygulama içi bildirime ek olarak uzaktan push kanalına iletilir; geçersiz cihaz token'ları devre dışı bırakılır.
- Yalnız hâlâ `Approved` olan randevular, hizmet bitişi `EndAtUtc` üzerine yapılandırılmış grace süresi eklendikten sonra Hangfire tarafından otomatik `NoShow` durumuna geçirilir; bekleyen hatırlatmalar bastırılır. `CheckedIn` ve `InProgress` randevular bu otomasyona girmez.
- Tenant gerektiren owner/employee policy'leri geçerli `tenant_id` claim'i olmadan çalışmaz. Rol ve tenant sınırları policy, session ve gerçek SQL Server testleriyle korunur.
- İşletme adresinde şehir, ilçe ve mahalle bağımlı listelerden seçilir. Sunucu resmi hiyerarşiyi doğrular, adresi geocode eder ve cihaz konumuyla karşılaştırır. Koordinat ve saat dilimi kullanıcı tarafından girilmez veya formda gösterilmez.

Operasyon kuralları, API yüzeyleri, sağlayıcı sınırları ve doğrulama yaklaşımı [Faz 6 dokümanında](docs/phase-6-free-operations.md) açıklanmıştır.

### Database setup

Yerel sırları yapılandırdıktan sonra temiz geliştirme veritabanını oluşturun:

```bash
dotnet ef database update \
  --project Ayarla.Infrastructure \
  --startup-project Ayarla.WebAPI
```

Migration geçmişi Faz 2'de veri korunması gerekmeyen geliştirme ortamı için yeni bir başlangıç olarak oluşturulmuştur. Bu başlangıç, sıfırlama öncesi bir ortama doğrudan uygulanmamalıdır. Faz 3 spatial migration'ı Faz 2 `Latitude`, `Longitude` ve `AvarageRating` verilerini yeni modele taşır. `CompleteAppointmentLifecycleIntegrity` migration'ı ise lifecycle alanlarını, durum geçmişi/security audit tablolarını ve idempotency/eşzamanlılık indekslerini ekler; legacy randevuları `System/LegacyImport` geçmişiyle dönüştürür ve legacy `Pending` randevuların teslim edilmemiş reminder'larını bastırır. Her iki veri dönüşümü gerçek SQL Server yükseltme testleriyle doğrulanır.

### Verification

```bash
dotnet restore Ayarla.slnx
dotnet build Ayarla.slnx --configuration Release --no-restore --warnaserror
dotnet test Ayarla.slnx --configuration Release --no-build --no-restore
```

Gerçek SQL Server tenant izolasyonu, employee/customer kilitleme, booking idempotency ve çakışma, lifecycle concurrency/audit, pending expiry/reminder gate, yorum güveni, spatial sorgu, QR replay, chat idempotency, reminder retry ve migration yükseltme testleri bağlantı sağlandığında normal test paketine dahil edilir:

```bash
AYARLA_TEST_SQLSERVER="Server=localhost,1433;Database=master;User Id=sa;Password=<password>;TrustServerCertificate=True" \
dotnet test tests/Ayarla.Infrastructure.Tests/Ayarla.Infrastructure.Tests.csproj \
  --configuration Release \
  --filter SqlServer
```

Testler her çalıştırmada benzersiz, geçici veritabanları oluşturur ve tamamlandığında siler. Değişken tanımlı değilse SQL Server testleri atlanır.
