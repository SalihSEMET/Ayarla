# Ziyaretçiye özel portföy demosu — paket 2

## Daha yeni bulut kabul kaydı — 2026-10-12

**En yeni ziyaret kuralı:** [Kısa hareketsizlik süresi](portfolio-idle-visit-recovery.md)
foreground heartbeat ile yenilenen 10 dakika idle / 2 saat mutlak sınır uygular.
Bu belgenin eski “sabit iki saat boyunca ayrılmış alan” açıklaması tarihçedir;
GUID/capability/RLS sınırları ve immutable baseline korunur.

**Son performans değişikliği:** [Hazır alan havuzu kaydı](portfolio-startup-performance.md)
yeni `demo.PoolSlots` kontrol düzlemini ve ayrı bakım worker'ını açıklar.
Canlı `CreateVisit` artık alan kopyalamaz/temizlemez; mevcut v5 slot template'i,
RLS, GUID/anahtar sınırları ve iki saat ziyaret yaşam süresi korunur.

Kullanıcının ayrıca verdiği public onayıyla site artık herkese açık;
[public yayın kaydı](portfolio-public-release.md) sabit adresi ve son durumu içerir.

Bu belgenin paket 2 altındaki “uygulanmadı/test edilmedi” ifadeleri o paketin
tarihsel durumudur. [Paket 4 devam kaydı](portfolio-cloud-release.md) daha yenidir:
ayrı Azure SQL kopyasında v5 template kuruldu ve ana iki ziyaretçi kabulü 46
kontrolle geçti. Profil/medya/kayıtlı arama/parola/mailbox ayrımı ve gerçek API
restart'ı doğrulandı; 55 başlangıç tablosu değişmedi. Ek 41 kontrolde 43 tablo RLS
okuma/policy metadata'sı, QR/refresh rolleri, iki ziyaretin canlı sohbet ayrımı,
sekiz logo ve diğer HTTP sınırları geçti. Geçici SQL yönetici kuralı kaldırıldı.
Kabulün kapsamı dışında kalan kontroller ve kullanım sınırları public yayın kaydında korunur.

v4 template Azure'da policy binding hatası verdiğinden artık canlı kurulum için
onu kullanma. v5, 43 RLS policy ve aynı grant'in compile zamanını nested EXEC
ile erteler; import edilmiş baseline, cleanup SQL ve yerel DB değişmez.
Genel uygulama suite'i veya kapsamlı yük/TTL/kota/admin/MFA kabulü yapılmış sayılmaz.

## Durum ve sınırlar

2026-10-11: `codex/visitor-demo-isolation`, başlangıç main `a2cc16e`.
Backend/SQL araçları: `5f213d7` (`feat(demo): isolate visitor data in bounded SQL workspaces`).
Önyüz: `a2d4855` (`feat(client): add private demo visits and recovery mailbox`).
**Geliştirme tamamlandı; canlı SQL/HTTP/tarayıcı izolasyon kabulü yapılmadı.**
Bu belge ve statik kontroller, herkese açık yazma erişimi için onay değildir.
İki ziyaretçiyle ayrı ortamda kabul kontrolü geçmeden public yayını açma.

- Yerel `localhost\SQLEXPRESS / Ayarla` DB'sine bu pakette bağlanılmadı;
  DROP, seed, migration, DML veya import yapılmadı. Paket 1'in özel BACPAC'ı korundu.
- API/frontend açılmadı. Azure/Vercel kaynağı oluşturulmadı, buluta veri gönderilmedi.
- Demo kapalı varsayılandır. Normal uygulamanın şeması, yerel verisi ve SMTP
  ayarları değiştirilmedi; hiçbir gerçek e-posta veya push gönderilmedi.
- Genel uygulama testleri için yeni onay gerekir. Derleme/model/SQL syntax
  kontrolleri davranış testi veya Azure SQL uyumluluk kanıtı değildir.

## Aynı hesap, ayrı ziyaretler

Tek fiziksel **ayrı** `*Portfolio` veritabanı kullanılacak. Yeni veritabanı başına
ücretli kaynak oluşturmak yerine sekiz geri dönüştürülebilir şema yuvası var:

| Alan | Görevi |
| --- | --- |
| `dbo`, `ops` | Import edilmiş değişmez başlangıç verisi; API kullanıcısına erişim yasak |
| `demo` | Kısıtlı prosedürlerle ziyaret kataloğu, şablonlar ve ortak değişmez görsel byte'ları |
| `demo_s01_dbo`, `demo_s01_ops` … `demo_s08_*` | Bir aktif ziyaretin 43 uygulama tablosu ve Keşfet fonksiyonu |

Her ziyaret rastgele yeni bir GUID ve 32 byte gizli erişim anahtarı alır. SQL'de
yalnız anahtarın SHA-256 özeti saklanır. API, `X-Ayarla-Demo-Session` başlığını
katalogdan doğrular; istemciden gelen şema, yuva veya ziyaret GUID'sini kabul etmez.
EF model önbelleği sekiz yuva ile sınırlı; eski yuva yeniden kullanılsa bile eski
ziyaret GUID'si yeni ziyaretle eşleşmez.

Aynı demo e-posta/parolasını kullanan iki kişi aynı fixture kimliklerini görür,
ancak hesap, işletme, randevu, yorum, hizmet, ekip, favori, mesaj, takvim ve
güvenlik değişiklikleri ayrı tablolara gider. Rol/işletme değiştirmek veya çıkış
yapıp başka demo hesabıyla giriş yapmak **aynı ziyaret** içinde kalır.

### Ziyaretin yaşam süresi

- Sabit süre: oluşturulduktan sonra **2 saat**; etkinlik süreyi uzatmaz.
- Web anahtarı yalnız API adresine bağlı `sessionStorage` alanındadır. Aynı
  sekmede normal yenileme çalışma alanını korur; kimlik oturumu bellekte olduğu
  için yeniden giriş gerekebilir. Yeni normal sekme yeni ziyaret açar.
- Tarayıcının **sekme geri yükleme / sekme çoğaltma / opener'dan sessionStorage
  kopyalama** davranışları eski anahtarı koruyabilir. Sekme kapatma kesin bir
  sunucu silme sinyali değildir. Kesin temiz başlangıç için **Yeni ziyaret**
  düğmesini kullan; iki bağımsız kişinin tarayıcıları aynı depolamayı paylaşmaz.
- Native demo derlemesinde anahtar ve kimlik oturumu yalnız süreç belleğindedir;
  uygulama süreci yeniden başladığında yeni ziyaret oluşur.
- Yeni ziyaret: onay ekranı → eski query/realtime tüketicilerini ayırma → kimlik
  ve query önbelleğini temizleme → eski ziyareti bitirme → yeni başlangıç.
  Ağ hatasında eski alan TTL ile sona erer; yerel anahtar tekrar kullanılmaz.
- Süresi dolan ziyaretin talepleri 409 `demo-visit-required` alır. Yazma işlemi
  yeni bir ziyarette otomatik tekrar edilmez; kullanıcı açıkça yeniden başlatır.
- Bitmiş alanlar sonraki ziyaret oluşturulurken transaction ve SQL application
  lock altında temizlenir. Aktif alanlar sıfırlanmaz. Tarayıcı kapanınca lease'in
  hemen boşalacağı iddiası yoktur; kullanılmayan lease de iki saate kadar yer tutar.

## Başlangıç verisi ve zaman

Paket 1'in baseline'ı kaynak olarak değişmeden kalır: sekiz işletme, 89 hesap,
32 çalışan, 96 hizmet ilişkisi, 4.704 çalışma aralığı, 160 randevu, 64 yorum ve
56 medya kaydı. Kullanıcı/parola, işletme ve ilişkili kimlikler yeniden üretilmez.

Yalnız ziyaret kopyasının tarihleri, fixture'ın yerel tarihi **2026-10-11** ile
bugünün İstanbul tarihi arasındaki farkın tam hafta bölümüne göre ilerletilir.
Haftanın günleri, çalışma saatleri ve olayların göreli sırası korunur. Bu bir
takvim simülasyonudur; her örnek randevunun gelecekte kalacağı veya tarihin
bugünle gün gün eşleşeceği garanti edilmez (en fazla altı gün fark olabilir).
Yerel/import edilmiş baseline tarihlerine UPDATE yapılmaz.

Geçici girişler, revocation, hesap doğrulama/kurtarma token'ları, konum kanıtları,
SMTP gönderim state/attempt/outbox, push cihazları, notification delivery/receipt,
reminder ve bekleme istekleri ziyaretlere **kopyalanmaz**. Eski Hangfire `jobs`
şeması işletilmez. Davet satırları korunur fakat eski davet bağlantısının gizli
özeti kopyada yenilenir; davet sahibinin authenticated inbox akışı kullanılabilir.
Rowversion ve computed alanlar SQL tarafından yeniden üretilir.

Baseline görsel byte'ları `demo.MediaBlobs` içinde bir kez tutulur. Ziyaret medya
satırı `BaselineContentId` ile onlara işaret eder. Silme/değiştirme yalnız ziyaretin
metadata'sını etkiler. Byte endpoint'i önce ziyaretin aktif/yayınlanmış işletme
ve çalışan metadata'sını denetler. Yeni yüklemeler ziyaretin kendi byte'larıdır.

## Sınırların uygulanması

- Demo DB adı `Portfolio` ile bitmeli; yerel `Ayarla` reddedilir. Ad kontrolü tek
  başına izolasyon değildir: ayrı DB, kısıtlı SQL kullanıcı ve tüm sınırlar şarttır.
- Runtime kullanıcı yalnız `ayarla_demo_runtime` rolünde olmalı; DBA/dbo,
  `db_owner`, `db_datareader/writer` veya şema yöneticisi kullanma. Başlangıçta
  `demo.CheckRuntime` CALLER yetkilerini kontrol eder ve uygunsuz kullanıcıda durur.
- Runtime rolüne baseline `dbo`/`ops` SELECT, DML ve EXECUTE yasaktır. Kontrol
  prosedürleri owner-context'te yalnız sabit, sunucuya ait şablonları işletir.
- EF'in bütün tabloları ve TVF'i ziyaret şemasına yönlenir. `IgnoreQueryFilters`
  ve bulk update/delete baseline'a dönmez. Raw SQL'de sunucu yuvasından üretilen
  şema adı ve parametreli değerler kullanılır; ek komut interceptor'ı yanlış şema
  referansını reddeder. Regex tek başına bir SQL güvenlik parser'ı sayılmaz.
- Her uygulama tablosunda sabit `VisitSlot`, CHECK, SQL RLS filter/block vardır.
  Bağlantı havuzundan her açılışta `SESSION_CONTEXT` ziyaret GUID'sine bağlanır;
  RLS geçerli katalog lease'ini denetler. Eski anahtar yeniden kullanılan yuvaya
  erişemez. Bu davranış henüz gerçek SQL'de kabul testine tabi tutulmadı.
- JWT ziyaret GUID'sine bağlıdır ve süresi lease sonunu geçmez. Başka ziyaretin
  başlığıyla kullanılamaz. WebSocket header taşıyamadığında doğrulanmış JWT ve
  aktif katalog kaydı kullanılır; hub metot scope'u ayrıca ziyaret/tenant bağlar.
- Chat/QR grupları, canlı alıcılar, presence, QR imzası, MFA/outbox/konum kanıtı
  şifreleme amaçları ziyaret GUID'sine bağlıdır. SQL yuva numarası grup anahtarı değildir.
- Yalnız ayrı demo modunda owner/admin assurance kolaylığı vardır; roller,
  tenant üyeliği, suspension ve yayın onayı korunur. Normal Production hâlâ
  admin ve ilgili owner MFA/e-posta güvenlik kapılarını uygular.

### Kaynak sınırları

En fazla sekiz aktif lease; kapasite dolunca yeni ziyaret 503 / `Retry-After: 60`
alır. Her tablo baseline sayısı + **500** satırla sınırlıdır (soft-deleted satırlar
da sayılır). Yeni yüklenmiş byte'ların toplamı ziyaret başına **8 MiB**; mevcut
2 MiB/görsel sınırı değişmez. SQL quota trigger'ları transaction lock kullanır;
EF demo yazmaları trigger uyumlu OUTPUT davranışını kullanır. Kota ihlali 409'dur.
İstek/IP limitleri normal API politikalarıyla devam eder.

Bu sınırlar sınırsız ziyaretçi, SQL Basic performansı veya toplam hosting ücreti
garantisi değildir. Aynı API SQL kullanıcısı güvenilir sunucu principal'ıdır;
parolasını ziyaretçilere vermek veya doğrudan SQL erişimi açmak yasaktır.

## Arka plan ve demo e-posta kutusu

Demo modu Hangfire server/dashboard/recurring job başlatmaz. Tek-instance demo
worker'ı yalnız aktif ziyaretleri yeni scope'larda işler: randevu yaşam döngüsü,
sıra, bekleme, reminder, QR ve uygulama içi bildirimler. Reminder processing lease
yeniden başlatmada toparlanır. Ziyaret başına 30 saniye deadline ve tur arası
30 saniye bekleme vardır. Süre dolduğunda SQL RLS erişimi keser.

SMTP sağlayıcısı zorunlu `DevelopmentSink`, delivery kapalı; dispatcher çalışmaz.
Gerçek Expo push gönderilmez ve istemci push registration açmaz. **Demo e-posta
kutusu** capability yetkisiyle yalnız ziyaretin süresi geçmemiş son 20 outbox
iletisini metin olarak gösterir. Doğrulama/davet bağlantısı aynı sekmede yerel
route'a gider; reset kodu kopyalanıp isteğin açıldığı ekranda kullanılabilir.
HTML, dış tab veya başka origin'e yönlendirme kullanılmaz.

API uyurken (scale-to-zero) worker çalışmaz; yeniden başlatmada/uyandırmada
işlem devam eder. Tek replica ve kalıcı Data Protection key ring yayın paketinin
önkoşuludur. Çoklu replica/backplane bu paketin kapsamında değildir.
Ziyaretçi kişisel bilgi/gerçek parola kullanmamalı; bu bir gerçek hesap hizmeti değildir.

## Kurulum araçları — şu an yalnız üretildi, uygulanmadı

`tools/Ayarla.DemoSchema` normal EF modelinden bütün 43 tabloyu çıkarır, FK
sırasına göre DDL/kopya/RLS/kota/cleanup SQL'i üretir. Model değişince desteklenmeyen
schema/PK veya bağımlılık döngüsünde durur. Hiçbir SQL bağlantısı açmaz; seed,
migration, import veya uygulama host'u başlatmaz. Çıktı yalnız yeni bir ignored
`artifacts/demo-schema/*.sql` olabilir; dosya üzerine yazılmaz.

Repo kökünde örnek:

```powershell
dotnet build tools/Ayarla.DemoSchema/Ayarla.DemoSchema.csproj --no-restore
dotnet tools/Ayarla.DemoSchema/bin/Debug/net10.0/Ayarla.DemoSchema.dll `
  'C:/Users/semet/Software/Ayarla/artifacts/demo-schema/visitor-isolation-new.sql' 2026-10-11
& './tools/validate-generated-demo-sql.ps1' `
  -Path 'C:/Users/semet/Software/Ayarla/artifacts/demo-schema/visitor-isolation-new.sql'
```

Fixture tarihini tahmin etme; farklı baseline'da onun private companion
`demo-dataset.json` tarihini kullan. Syntax aracı paket 1'de kurulmuş SqlPackage
170.5.96 ScriptDom DLL'sine ihtiyaç duyar. Her iç/dış SQL batch'i parse eder;
gerçek izin, transaction, TVF, RLS, trigger veya clone başarısını çalıştırmaz.

Bu paketin son çıktısı **`artifacts/demo-schema/visitor-isolation-v4.sql`**.
v1/v2/v3 taslakları uygulanmadı; kullanma. Tracked `control-plane.sql` bir
**üretici girdisidir**, doğrudan çalıştırılacak kurulum dosyası değildir.
Üretilen her dış batch ayrı DB adı kontrolü taşır (SQL istemcisi hata sonrası
devam etse bile yerel `Ayarla`'ya kurulum yapmaz).

Gelecek bulut paketi ayrıca onayla: özel baseline'ı yeni Portfolio DB'ye import
et → hedef/schema uyumluluğunu denetle → üretilmiş SQL'i hedefte gözden geçirerek
uygula → yalnız runtime rolünde ayrı SQL kullanıcı oluştur → ayrı hosting sırlarını
kur → erişim kontrollü runtime kabulü yap. **Yerel Ayarla üzerinde demo setup veya
EF migration çalıştırma.** Normal EF migration dosyaları değiştirilmedi.

Gerekli gelecek ayarlar (şimdi etkinleştirilmedi):

- API `PortfolioDemo__Enabled=true`; yalnız ayrı `ConnectionStrings__DefaultConnection`.
- API `ASPNETCORE_ENVIRONMENT=Production`, HTTPS client origin/CORS;
  `AccountEmail__ClientBaseUrl`, JWT/QR anahtarları ve kalıcı Data Protection.
- İstemci build `EXPO_PUBLIC_DEMO_MODE=true` ve ayrı HTTPS `EXPO_PUBLIC_API_URL`.
  Yanlış API/önyüz mode eşleşmesi kabul kontrolünde reddedilmelidir.
- `.env.example` ve tracked API ayarı `false`; `EXPO_PUBLIC_*` sır değildir.

## Kabul kapısı — yeni onayla, ayrı ortamda

1. Import başarı/uyumluluğu ve baseline tablo/medya/login envanteri; fiziksel
   rowversion fingerprint eşitliği zorunlu sayılmaz.
2. SQL setup gerçekten iki schema, 43 tablo, TVF, RLS, kota trigger'ı kuruyor mu;
   runtime kullanıcısı baseline/diğer slot/süresi dolan slotu okuyup yazabiliyor mu?
3. İki bağımsız ziyaret aynı owner/customer/employee/admin hesabına girsin.
   A'daki şifre/MFA/silme/ekleme/mesaj/görsel/randevu/rol değişimi B'ye geçmesin.
4. HTTP/v1/raw SQL/bulk/`IgnoreQueryFilters`, header/JWT çaprazlama, WebSocket
   scope ve QR/token çaprazlama ile boş/yanlış/expired capability reddi.
5. Özel mailbox'ta A'nın kod/bağlantısını B göremesin/kullanamasın; kodla parola
   sıfırlama, e-posta doğrulama ve davet akışları; SMTP/Expo sıfır dış gönderim.
6. Reset, normal refresh, sekme restore/çoğaltma davranışı, sekiz alan kapasitesi,
   iki saat expiry, quota, worker restart/scale-to-zero ve slot recycle.
7. Normal demo-kapalı kurulumun assurance ve auth davranışı korunuyor mu?
8. İşlemler sonrası baseline hâlâ değişmez mi; SQL Basic'te clone gecikmesi ve
   kaynak sınırları kabul edilebilir mi? Başarılı sonuç olmadan public açma.

## Statik dayanaklar

- API ve SQL üreticisi .NET build: sıfır warning/error.
- TypeScript ve değişen on dosyada hedefli ESLint: başarılı.
- Çevrimdışı Expo web/Android/iOS export: başarılı; web için 111 statik route,
  native için Hermes bundle üretildi. APK/IPA kurulumu veya cihaz testi değildir.
  Derleme demo modu açık, geçersiz örnek API adresi ve dotenv kapalı olarak
  yalnız `artifacts/demo-isolation-export` içine yapıldı; API açılmadı.
  İlk sandbox denemesi Hermes geçici dosya yazma izninde durdu; uygun izinli
  tekrar başarılı oldu. Yerel `.env` ve normal runtime ayarları değişmedi.
- Sekiz EF model yuvasında 43 tablo mapping'i ve `IgnoreQueryFilters` SQL üretimi:
  başarılı, SQL bağlantısı açılmadı.
- ScriptDom: 217 dış/iç fragment, syntax error yok. SQL uygulanmadı.
- HTTP/UI/SMTP/entegrasyon/birim testleri çalıştırılmadı.

## Teknik referanslar

- [EF model cache key ile farklı modeller](https://learn.microsoft.com/en-us/ef/core/modeling/dynamic-model)
- [SQL Server row-level security](https://learn.microsoft.com/en-us/sql/relational-databases/security/row-level-security?view=sql-server-ver17)
- [EF SQL Server ve trigger uyumlu OUTPUT davranışı](https://learn.microsoft.com/en-us/ef/core/providers/sql-server/misc)
- [Expo 57 Image source headers](https://docs.expo.dev/versions/v57.0.0/sdk/image/)
