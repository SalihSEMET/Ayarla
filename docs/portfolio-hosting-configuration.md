# Portföy yayın yapılandırması — paket 3 (2026-10-11)

Güncel public site adresi ve 2026-10-12 yayın durumu:
[herkese açık yayın kaydı](portfolio-public-release.md).

Bu belge paket 3'ün tarihsel geliştirme kaydıdır. Gerçek Sweden Central kurulumu,
kısıtlı API/korumalı Vercel dağıtımı ve 2026-10-12 kabul sonuçları için
[paket 4 kaydını](portfolio-cloud-release.md) esas al; aşağıdaki “henüz” ifadeleri
güncel bulut durumunu değil paket 3 kapanışını anlatır.

**Yapılandırma geliştirmesi tamamlandı; site henüz yayımlanmadı.**
Branch `codex/portfolio-hosting-configuration`, başlangıç main `94989bf`.
Kilometre taşları: API/container `fbadc5c`, Vercel build `9cccac7`, Azure şablonları
`53cccb0` (İngilizce Conventional Commits).
Yerel `localhost\SQLEXPRESS/Ayarla` DB'sine bu pakette bağlantı açılmadı;
import/migration/seed/reset yapılmadı. Önceki özel BACPAC ve bütün veriler korunur.
API/frontend kapalıdır. Azure/Vercel hesabına giriş, kaynak oluşturma, image
upload, deployment, gerçek SMTP/push ve uygulama kabul testleri yapılmadı.

## Hazırlanan yapılandırma

- Root `Dockerfile`: .NET 10 Ubuntu Noble çok aşamalı build, framework-dependent
  publish, non-root UID 1654, port 8080, Production. `.dockerignore` yalnız dört
  API projesini ve build metadata'sını alır; yerel Development ayarları, secrets,
  DB/export dosyaları, build sonuçları ve frontend context'e girmez.
- `PortfolioHosting:Enabled` normal ayarlarda **false**. Açık olduğunda Linux,
  Production ve ayrı `*Portfolio` demo DB'si gerekir. Azure SQL TLS sertifikası
  doğrulanır, bağlantı havuzu en fazla 20 olmalıdır. Yerel çalışma değişmez.
- HTTPS gateway'den gelen yalnız son proxy hop'u işlenir. Explicit, dar CIDR
  listesi zorunlu; trust-all ve otomatik forwarded-header trust reddedilir.
  IPv4-mapped IPv6 karşılığı da aynı IP kümesiyle eşlenir. Middleware redirect,
  authentication ve IP rate-limit işlemlerinden önce çalışır.
- API `AllowedHosts`, tek HTTPS CORS origin'i ve e-posta linklerinin client
  origin'i açıkça eşleşmelidir. CORS kimlik doğrulama yerine geçmez.
- API yanıtları `no-store`; health endpoint'leri de yalnız kaba durum döndürür.
  `/health/live` süreç, `/health/ready` üç saniye sınırlı `SELECT 1` kontrolüdür.
  İç probe HTTP'si redirect edilmez; SQL hata/credential ayrıntısı yayımlanmaz.
- Data Protection key ring `/var/ayarla/keys` üzerinde gerçek Linux mount ister;
  aynı isimli ephemeral klasör yetmez. Azure Files kalıcılığı + hosting secret
  store'daki RSA PFX ile key XML'leri uygulama seviyesinde şifrelenir.
- Client `build:portfolio`, mevcut Expo **57** sürümünü ve lockfile'ı korur.
  Sadece bu build'de `web.output=single`; normal static/native config değişmez.
  Değişken demo entity ID'lerini build sırasında enumerate etmek gerekmez.
  Expo SPA HTML'ine mevcut Ayarla favicon'u ve Türkçe `lang` eklenir.
- `vercel.json`: statik `dist`, SPA fallback, güvenlik header'ları; yalnız hash'li
  Expo bundle'ları uzun cache alır. App shell `no-store` kalır. Git automatic
  deployment **false**: branch/main push'u yayın onayını atlamaz. CI deploy yok.

## Vercel'de gelecekte ayarlanacaklar

Project Root Directory: `apps/ayarla-client`, framework **Other**, Node **24.x**.
Install: `corepack pnpm install --frozen-lockfile`; build: `pnpm run build:portfolio`.
Repo `packageManager` değeri **pnpm 11.19.0**; bağımlılık güncellemesi yapılmadı.
Corepack için gerekirse Vercel project setting `ENABLE_EXPERIMENTAL_COREPACK=1`.

| Değişken | Değer / kapsam |
| --- | --- |
| `EXPO_PUBLIC_DEMO_MODE` | `true`, yalnız portföy projesi |
| `EXPO_PUBLIC_API_URL` | gerçek API HTTPS origin'i, son `/` olmadan |
| `EXPO_PUBLIC_ALLOW_HTTP` | `false` |

Bu değerler **kamuya açık build-time config**'tir. SQL, JWT, QR, SMTP ve PFX
sırları Vercel'e veya `EXPO_PUBLIC_*` değişkenlerine konulmaz. Script `.env`
yüklemeyi kapatır, yerel `.env` üzerine yazmaz, API'ye istek göndermez. Env
değişikliği yeni build ister; eski bundle otomatik değişmez. Ayrı bir Vercel
project kullanılacak; normal uygulamanın ortamları yeniden kullanılmayacak.

Yayın öncesi erişim korumalı deployment'ın **gerçek origin'i** API CORS ve client
linklerine verilmelidir. Preview URL'si ile production alias'ını eşit sanma.
Kabul sonrası sabit public alias'a geçerken API origin izinlerini koordine et;
eski preview origin'ini kalıcı wildcard ile açık bırakma. Vercel auth koruması
API'yi korumaz; API'nin kendi staging IP restriction'ı vardır.

## Azure şablonları — henüz uygulanmadı

`infra/portfolio/foundation.bicep` ve `api.bicep` yalnız deklaratif hazırlıktır.
Yeni, projeye özel West Europe resource group ve yeni kaynak adları gerektirir;
mevcut kaynağın üstüne körlemesine deployment yapılmaz.

Foundation: SQL Basic **5 DTU / 2 GB**, `AyarlaPortfolio`; Consumption managed
environment; private Azure Files key-ring share (1 GiB kota, Standard LRS).
Varsayılan Log Analytics/ACR/NAT Gateway/paid dedicated profile oluşturmaz.
Storage shared key yalnız authenticated Files mount için kullanılır; anonymous
blob erişimi kapalıdır. Public network endpoint, anonymous erişim demek değildir.
Storage account key uygulama env'ine veya template output'una yazılmaz.

API: 0,5 vCPU / 1 GiB, min replica 0, max replica 1, Single revision,
HTTPS-only ingress + WebSockets; başlangıç TCP, live/ready HTTP probe'ları.
HTTP probe `Host` değeri açık API FQDN'sidir. Health poll 30 saniyedir.
Azure Files mount `uid=1654,gid=1654,dir_mode=0700,file_mode=0600` ister.
`publishPublic=false` varsayılandır; tester IP allow list'i boş olamaz.

`@secure()` parametreleri Container Apps secret referanslarına bağlanır:
runtime SQL, JWT/QR signing keys, PFX base64/password. SQL administrator
uygulama connection string'inde kullanılmaz. SQL runtime principal'ın paket 2
DENY/RLS/control-plane izinleri kurulmadan API açılmaz; startup CheckRuntime
fail-closed kalır. Demo gerçek SMTP/push göndermez; özel uygulama içi e-posta
kutusu kullanır. Gmail user secrets bu image'a kopyalanmaz.

Örnek runtime connection string **değer şablonu** (gerçek sır değil):

```text
Server=tcp:<yeni-server>.database.windows.net,1433;Database=AyarlaPortfolio;User ID=<demo-runtime>;Password=<hosting-secret>;Encrypt=True;TrustServerCertificate=False;Max Pool Size=20;Connect Timeout=10;
```

Gelecekte deploy parametreleri `*.private.json` gibi ignored dosyalarda veya
secure interactive girişte tutulur. Parolaları komut satırına, sohbet/commit'e,
public template parametrelerine veya deployment output'una koyma. BACPAC her
demo hesabının parolası yayımlansa bile **özel** kalır.

## Yeni onayla uygulanacak sıra / yayın kapıları

1. Öğrenci subscription, kalan kredi, bölge/SKU availability, spending limit ve
   portal maliyet tahminini doğrula. Yeni group/adlarla gerçekten yeni kaynak
   kurulduğunu kontrol et; mevcut SQL DB'yi hedefleme. Bicep derlemesi Azure
   yetki/quotası/availability/fiyatını doğrulamaz.
2. Gerçek Linux Docker build + native Skia/timezone bağımlılık kontrolü. Public
   GHCR image seçeneği için ayrıca onaylı upload; yalnız API source context'i.
   Çalıştırılan image `@sha256:<digest>` ile pinlenmeli. Temel .NET image tag'ı
   servicing patch'leriyle değişebilir; build sonucu digest'i kaydet. Registry
   parolası gerekirse ayrıca güvenli secret ayarı; örnek şablon public image içindir.
3. Yeni boş Azure SQL kopyasına özel BACPAC import. Sql170 provider/Azure SQL
   uyumluluğu gerçek import sırasında kontrol edilecek; bugünkü başarı iddiası
   yok. Sonra yalnız bulut kopyasında paket 2 kurulum SQL'i ve least-privilege
   principal. Yerel Ayarla'ya hiçbir SQL komutu/migration/DML gönderme.
4. SQL firewall başlangıçta kapalıdır. Yalnız onaylı admin IP ve app'in gerçek
   `outboundIpAddresses` IP'lerini tek tek ekle; **0.0.0.0 allow Azure services**
   veya geniş bölge listesi açma. ACA outbound IP'leri değişebilir: bağlantı
   kesilirse doğrulayarak güncelle, sessizce herkese açma. Sabit NAT/private
   network maliyeti bu ücretsiz odaklı pakette onaylanmış sayılmaz.
5. Gateway'in gerçek immediate proxy CIDR'lerini kontrollü ortamda doğrula.
   Şablonda CIDR varsayılanı yok. Public X-Forwarded-For, SQL outbound IP'si ve
   ingress public IP'si proxy peer IP'si yerine geçmez. HTTPS redirect loop,
   spoofed forwarding ve IP rate-limit kabulü geçmeden public açma.
6. Yeni RSA private PFX ve random JWT/QR sırlarını güvenli yerelde oluştur,
   Container Apps secrets'e aktar; key-ring mount erişimini doğrula. Restart'ta
   aynı PFX/key ring/app-name korunmalı. Her redeploy'da cert/key üretme.
   PFX rotasyonu eski key XML'lerini çözmek için eski cert'leri de gerektirir;
   eski cert'i silerek rotation yapma. Private recovery kopyası sakla.
7. Erişim kontrollü API/frontend üzerinde **ayrıca onaylı** iki ziyaretçi,
   role-switch, CRUD/bulk/medya/hub/job, TTL/reset, DB baseline değişmezliği,
   restart/anahtar kalıcılığı, API cache/CORS/probe, dinamik deep link/favikon
   kabulü. Yanlış config/izinlerde fail-closed davranışı doğrula.
8. Kullanıcı kontrolü sonrası ayrı public release onayı: API allow list'i
   kaldırma, Vercel public alias ve koordineli client origin. Yalnız fixture
   girişlerini yayımla; yönetim/bulut sırlarını ve export dosyalarını yayımlama.

## Zamanlama, revision ve maliyet sınırları

Demo Hangfire/baseline `jobs` çalıştırmaz; yalnız aktif visitor lease'leri için
scope açan worker vardır. **Scale-to-zero'da worker yoktur**: reminder, sıra,
uygunluk bildirimi ve QR yayınları API yeniden aktif olana kadar gecikebilir.
30 saniye poll gerçek zaman SLA'sı değildir; sekiz ziyaret × işlem süresi buna
eklenir. Siteyi sürekli uyandıran ping/cron veya min replica 1 otomatik eklenmez.

In-memory SignalR/session registry ve worker tek instance varsayar. Max replica 1
ve Single revision, rolling replacement sırasında sıfır overlap garantisi değildir.
**Yeni revision öncesi bakım/drain, aktif ziyaret kalmaması ve eski revision'ın
deactivate edilmesi gerekir**; bu ilk düşük maliyetli demo kesintisiz redeploy
vaat etmez. Çoklu instance/backplane/distributed worker kilidi ayrı geliştirme
ve onay ister. SQL persistent state/key ring, tek başına realtime backplane değildir.

Sekiz slot/iki saat TTL, satır/medya kotası paket 2'de tanımlıdır. Havuz 20 ve
replica 1 performans veya fatura üst sınırı garantisi değildir. SQL Basic için
önceki yaklaşık 5 USD/ay tahmini **yalnız DB**'dir. Azure Files işlemleri, storage,
API kota aşımı ve network ayrıca ücretlenebilir. Budget uyarısı harcamayı kesmez;
öğrenci spending limit kaldırılmaz/PAYG'ye kendiliğinden geçilmez. Kaynak kurmadan
portal tutarını tekrar doğrula. Log Analytics kapalı olduğu için kalıcı log
incelemesi sınırlıdır; log storage/telemetry eklemek ayrıca maliyet onayı ister.

## Bu paketteki kontroller

- .NET API Release build: **0 uyarı / 0 hata**.
- TypeScript ve değişen client config/build script ESLint: başarılı.
- Çevrimdışı portfolio SPA export: başarılı, `artifacts/portfolio-web`, favicon
  ve Türkçe HTML mevcut. Sahte `.invalid` HTTPS API origin'iyle derlendi; gerçek
  API isteği yok. Web UI/browser testi değildir.
- Resmî Bicep **0.47.16** checksum doğrulandı, yalnız ignored `artifacts/tools`
  altına kuruldu. İki Bicep dosyası ARM JSON'a derlendi; Azure'a bağlanılmadı.
- Kullanılan bütün Vercel JSON alanları resmî şemanın ilgili alt şemalarıyla
  doğrulandı. Resmî belgenin kullanılmayan experimental trigger alanlarındaki
  draft-04/numeric exclusiveMinimum uyumsuzluğu nedeniyle bütün şema metninin
  meta-validation'ı geçmedi; kullanılan alt şemalar değiştirilmeden ayrıldı.
- `git diff --check` ve private/çıktı/araç dosyalarının ignore kontrolü başarılı.
- Docker/Azure CLI bu makinede yok: gerçek Linux image build ve cloud what-if
  yapılmadı. ARM compile, Dockerfile source incelemesi veya .NET build bunların
  yerine geçmiş sayılmaz. Uygulama testleri yasak kapsamında çalıştırılmadı.

## Dayanaklar

Expo sürüme özel kurallar nedeniyle [SDK 57 config](https://docs.expo.dev/versions/v57.0.0/config/app/)
korundu; [Expo web yayın rehberi](https://docs.expo.dev/guides/publishing-websites/)
SPA export/fallback seçimini destekler. [Vercel Git yapılandırması](https://vercel.com/docs/project-configuration/git-configuration)
otomatik yayını kapatmayı, [statik yapılandırma](https://vercel.com/docs/project-configuration/vercel-json)
header/build ayarlarını açıklar. Sır/public env ayrımı Vercel env-vars skill'iyle
ele alındı; herhangi bir Vercel env pull/deploy yapılmadı.

[ASP.NET proxy güveni](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0),
[Data Protection kalıcılığı/şifreleme](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-10.0),
[ACA probe'ları](https://learn.microsoft.com/en-us/azure/container-apps/health-probes),
[Azure Files mount](https://learn.microsoft.com/en-us/azure/container-apps/storage-mounts),
[ACA network/IP değişkenliği](https://learn.microsoft.com/en-us/azure/container-apps/networking)
gelecekteki kabul kapılarının dayanaklarıdır; bu belgeler gerçek deployment'ın
başarılı olduğuna dair kanıt değildir.
