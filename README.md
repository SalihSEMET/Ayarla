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
* **Kimlik Doğrulama:** Custom JWT & Refresh Token (ASP.NET Identity kullanılmadan, esnek rol/tenant tabanlı yetkilendirme)
* **Kimlik Tanımlayıcılar:** Zaman sıralı UUIDv7 (`Guid.CreateVersion7`)

## ✨ Çekirdek Özellikler

* **Güvenilir Tenant Bağlamı:** Tenant sınırı istek gövdesinden veya route değerinden değil, doğrulanmış JWT içindeki `tenant_id` claim'inden türetilir.
* **TOTP Tabanlı Dinamik QR Mesai Sistemi:** Personel giriş/çıkış loglarını manipülasyondan koruyan, 30 saniyede bir şifrelenmiş zaman damgasıyla yenilenen SignalR destekli QR okuma sistemi.
* **Gelişmiş Çakışma Yönetimi:** Yüksek eşzamanlılıklı (High Concurrency) randevu taleplerinde çakışmaları önleyen kilit (lock) algoritmaları.
* **Çalışan Otonomisi:** Personelin kendi slotlarını, molalarını ve hizmet sürelerini belirleyip yönetici onayına sunabildiği esnek takvim yapısı.

## Local Development Configuration

Secrets are intentionally excluded from tracked configuration files. Configure local values with [.NET User Secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets):

```bash
dotnet user-secrets set --project Ayarla.WebAPI "ConnectionStrings:DefaultConnection" "<your-local-sql-server-connection-string>"
dotnet user-secrets set --project Ayarla.WebAPI "JwtSettings:SecretKey" "<a-random-secret-of-at-least-32-bytes>"
```

For deployed environments, use the platform's secret manager or environment variables:

- `ConnectionStrings__DefaultConnection`
- `JwtSettings__SecretKey`

Credentials that have ever been committed to source control must be treated as compromised and rotated before reuse.

## Phase 1 Identity Foundation

Faz 1 kimlik modeli bir kullanıcının platform genelinde ve farklı tenant'larda birden fazla role sahip olmasını destekler. `Customer` ve `SuperAdmin` platform rolleridir; `BusinessOwner` ve `Employee` rolleri bir tenant üyeliği gerektirir. Bu ayrım hem domain kuralları hem de SQL constraint ve benzersiz indeksleriyle korunur.

Kimlik uçları:

- `POST /api/auth/register`: müşteri hesabı ve ilk access/refresh oturumunu oluşturur.
- `POST /api/business/register`: yeni veya mevcut müşteri hesabı için işletme ve `BusinessOwner` üyeliği oluşturur.
- `POST /api/auth/login`: isteğe bağlı `tenantId` seçimini üyelik üzerinden doğrular.
- `POST /api/auth/select-tenant`: doğrulanmış kullanıcı için yeni tenant oturumu oluşturur.
- `POST /api/auth/refresh`: refresh token'ı tek kullanımlık olarak döndürür ve token ailesini korur.
- `POST /api/auth/revoke`: refresh oturumunu sonlandırır; bilinmeyen token'larda da güvenli biçimde aynı sonucu döndürür.

Access token'lar kısa ömürlüdür ve yalnızca kullanıcı, rol ve güvenilir tenant claim'lerini taşır. Ham refresh token yalnızca istemciye döner; veritabanında SHA-256 özeti saklanır. Rotation işlemi SQL Server `rowversion` ile eşzamanlı kullanıma karşı korunur. Anonim kimlik uçları IP bazlı istek sınırına tabidir.

## Phase 2 Business and Booking Core

Faz 2, işletme operasyonlarını ortak `ops` şemasına taşıyarak çalışan üyeliği, hizmet onayı, çalışma takvimi ve eşzamanlılığa güvenli rezervasyon akışını tamamlar.

- İşletme yöneticisi `POST /api/Employee` ile daha önce kayıt olmuş bir Ayarla kullanıcısını e-posta adresinden çalışan profiline bağlar. İşlem aynı tenant için `Employee` rolünü atomik olarak ekler; çalışan mevcut kimlik uçlarından giriş yapar.
- Çalışan `POST /api/EmployeeService/proposals` ile hizmet süresi ve buffer önerir. İşletme yöneticisi öneriyi onaylar veya gerekçeyle reddeder; yalnızca onaylı hizmetler rezervasyona açılır.
- İşletme yöneticisi `/api/employee-schedules` uçlarından tarih ve yerel saat bazlı çalışma aralıklarını yönetir. Çakışan aralıklar reddedilir.
- `GET /api/Appointment/available-slots` işletmenin saat dilimini kullanarak uygun saatleri hesaplar ve UTC zaman damgaları döndürür.
- Müşteri `POST /api/Appointment/book` ile UTC offset'i içeren bir başlangıç zamanı gönderir. Hizmet süresi ile buffer birlikte müsaitliği kapatır.
- Rezervasyon oluşturma, çalışan satırı üzerinde transaction süresince SQL Server kilidi alır ve kilit içinde müsaitliği yeniden hesaplar. Aynı çalışan ve zaman için yarışan isteklerden yalnızca biri kaydedilir.
- Randevu durumları domain state machine üzerinden `Pending → Approved/Canceled` ve `Approved → Completed/Canceled/NoShow` geçişleriyle sınırlandırılır.

İşletme kaydı `TimeZoneId` alanı ister; varsayılan değer `Europe/Istanbul`'dur. Veritabanındaki randevu zamanları UTC olarak tutulur ve materialize edilir. Uç sözleşmeleri ve çalışma örnekleri [Faz 2 rezervasyon dokümanında](docs/phase-2-booking-core.md) açıklanmıştır.

### Database setup

Yerel sırları yapılandırdıktan sonra temiz geliştirme veritabanını oluşturun:

```bash
dotnet ef database update \
  --project Ayarla.Infrastructure \
  --startup-project Ayarla.WebAPI
```

Migration geçmişi veri korunması gerekmeyen geliştirme ortamı için yeni bir başlangıç olarak oluşturulmuştur. Bu migration'lar mevcut verisi korunması gereken bir ortama doğrudan uygulanmamalıdır.

### Verification

```bash
dotnet restore Ayarla.slnx
dotnet build Ayarla.slnx --configuration Release --no-restore --warnaserror
dotnet test Ayarla.slnx --configuration Release --no-build --no-restore
```

Gerçek SQL Server tenant izolasyonu ve kilitleme testi, bağlantı sağlandığında normal test paketine dahil edilir:

```bash
AYARLA_TEST_SQLSERVER="Server=localhost,1433;Database=master;User Id=sa;Password=<password>;TrustServerCertificate=True" \
dotnet test tests/Ayarla.Infrastructure.Tests/Ayarla.Infrastructure.Tests.csproj \
  --configuration Release \
  --filter FullyQualifiedName~SqlServerBookingIntegrationTests
```

Test her çalıştırmada benzersiz, geçici bir veritabanı oluşturur ve tamamlandığında siler. Değişken tanımlı değilse bu test atlanır.
