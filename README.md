# 🚀 Ayarla - B2B2C Randevu Pazar Yeri ve İşletme Yönetim Platformu

**Ayarla**, hizmet sektöründeki randevulu işletmeler (kuaförler, güzellik merkezleri, salonlar) ile son kullanıcıları tek bir ekosistemde buluşturan, yeni nesil bir SaaS pazar yeri (marketplace) platformudur. 

Geleneksel, katı randevu sistemlerinin aksine Ayarla; çalışanlara kendi hizmet sürelerini ve kotalarını belirleme otonomisi sunarken, işletme yöneticilerine gelişmiş ciro takibi ve personel mesai yönetimi sağlar.

## 🏗 Mimari ve Teknoloji Yığını

Proje, yüksek trafikli pazar yeri aramalarını ve işletme verilerinin güvenli tenant izolasyonunu birlikte sağlayan bir **modüler monolit** olarak geliştirilmektedir. Standart planlar için hedef veri modeli; `dbo` platform tabloları ile `ops` şemasında `TenantId` kullanılarak mantıksal olarak ayrılan operasyon tablolarından oluşur. Ayrıntılı karar ve geçiş planı [ADR 0001](docs/architecture/adr/0001-multi-tenancy-strategy.md) içinde kayıtlıdır.

Faz 1 sırasında mevcut tenant-başına-şema prototipi yalnızca geçiş uyumluluğu için korunmuştur. Dinamik şema seçimi Faz 2'de kaldırılıp operasyon tabloları ortak `ops` modeline taşınacaktır.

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
