# Portfolio demo — yayın planı ve devam notu

## Güncel durum — 2026-10-12

**En yeni kayıt:** [Demo hareketsiz ziyaret düzeltmesi](portfolio-idle-visit-recovery.md)
v7 revision'ını, kullanıcının sahipli sekiz ziyareti kapatma onayını ve güncel
ziyaret süresi/kabul davranışını içerir.

**Son güncelleme:** [Sürekli açık API ve hazır ziyaret havuzu](portfolio-startup-performance.md)
ile açılış isteğinden ağır kopyalama/temizlik ayrıldı. Güncel revision, kabul,
maliyet ve güvenli devam bilgisi bu kayıttadır. Önceki min 0 ifadeleri tarihçedir.

**Public yayın tamamlandı:** Kullanıcı manuel kontrollerini bitirip herkese
açma onayı verdi. [Sabit demo adresi ve güncel yayın/işletim kaydı](portfolio-public-release.md)
esas alınır. Aşağıdaki kısıtlı erişim ifadeleri önceki paketlerin tarihçesidir.

Kullanıcı, mevcut eğitim verisini koruyan herkese açık bir portföy demosunu
onayladı. Önerilen mimari: **Vercel Hobby önyüz + Azure Container Apps Consumption
API + Sweden Central Azure SQL Basic**. West Europe öğrenci aboneliğinin bölge
politikası nedeniyle kullanılamıyor; Sweden Central değişikliği kullanıcı
tarafından ayrıca onaylandı. [Paket 4 devam kaydı](portfolio-cloud-release.md)
gerçek hesap/dağıtım durumunu içerir. Ücretli kaynak oluşturma, buluta veri yükleme
veya gerçek yayın ilk üç geliştirme paketinde yapılmadı. Paket 3 container,
Vercel SPA ve Azure şablon yapılandırması tamamlandı;
[güncel hosting kaydı](portfolio-hosting-configuration.md) kalan yayın kapılarını içerir.

Bu belge önceki “halka açılmayacak” ve runtime açık ifadelerinden daha yenidir.
**Yerel API ve frontend kapalıdır** (5165/8081). Ayrı bulut API'si dar test IP
kısıtıyla, Vercel önyüzü erişim korumasıyla çalışıyor; herkese açık yayın değildir.
Ana iki ziyaretçi/restart kabulü (46) ve ek sınır kabulü (41) geçti; geçici yönetici
SQL IP kuralı kaldırıldı. İnsan kontrolü/public onayı ayrı kapılardır; sonuçları
paket 4 kaydından oku. Eski belgelerdeki PID'ler tarihçedir;
gelecekte yeniden doğrulamadan süreç durdurma/başlatma yapma.

## Kullanıcı sınırları

- Yerel `localhost\SQLEXPRESS / Ayarla` başlangıç verisini asla DROP/reset/seed,
  migration veya DML ile değiştirme. Önceki reset izinleri artık geçerli değildir.
- Buluttaki baseline ayrı bir kopya olacak. İşletmeler, kullanıcılar, çalışanlar,
  hizmetler, takvimler, randevular, yorumlar ve görseller korunacak.
- Aynı yayımlanmış demo hesabına giren iki ziyaretçinin değişiklikleri birbirini
  etkilemeyecek. Ziyaretçi rol değiştirdiğinde kendi çalışma alanını kullanacak.
- Yeni ziyaret başlangıç verisini görür; aynı ziyaret içindeki normal sayfa
  yenilemesi çalışma alanını kaybetmez. Ziyaretin ne zaman bittiği ve TTL/reset
  düğmesinin davranışı [ziyaretçi izolasyonu kaydında](visitor-demo-isolation.md)
  tanımlıdır. Sekme restore/çoğaltma istisnası ve iki saat TTL açıkça belirtilmiştir.
- Demo hesabı e-posta/parolası sonradan yayımlanabilir; SQL, SMTP, JWT, QR,
  şifreleme ve bulut sırlarını asla yayımlama. BACPAC bir kamu demo dosyası değildir.
- Her paket ayrı `codex/*` branch, önemli işlerde İngilizce Conventional Commits,
  normal main merge/push ve uzak SHA kontrolüyle teslim edilir; sonra durulur.
- Genel uygulama testleri hâlâ ayrı kullanıcı onayı ister. Statik kontroller ve
  bu ilk paketin gerçek salt-okunur veri/export işlemleri uygulama kabul testi
  değildir. Yayın öncesi iki ziyaretçi izolasyonu ayrıca onayla doğrulanmalıdır.

## Paket 1 — baseline koruma ve aktarım hazırlığı (tamamlandı)

Branch: `codex/cloud-baseline-preservation`; başlangıç main: `a6e27f4`.
Araç commit'i: `8e63fec` (`feat(tooling): export a read-only private database baseline`).

[prepare-cloud-baseline.ps1](../tools/prepare-cloud-baseline.ps1) yalnız sabit yerel
Ayarla DB'sine Windows authentication ile bağlanır. Açık opt-in olmadan çalışmaz;
API/frontend listener varsa durur. SQL komutları SELECT'tir; aktarım boyunca
salt-okunur Serializable transaction'ın shared/range kilitleri tutulur. DB'yi
READ_ONLY yapmaz, bağlantıları zorla kapatmaz, import/migration/seed çalıştırmaz.
Sonunda transaction kapanır; kilitler bırakılır.

Microsoft SqlPackage **170.5.96** yalnız Git-ignored
`artifacts/tools/sqlpackage` altında kuruldu. Export, şema doğrulaması açık ve
dosya üzerine yazma kapalı olarak başarıyla tamamlandı. 55 tablonun tüm
sütunlarından üretilen sıralı SHA-256 satır hash'leri ve kayıt sayıları export
öncesi/sonrası aynıdır. Hash formatı NULL/boş değerleri ayırır; coğrafi verinin
SRID içeren binary temsilini ve medya byte'larını da kapsar.

Özel yerel paket:

`artifacts/cloud-baseline/Ayarla-20261011T142943Z-b3fa5942/`

- `Ayarla.private.bacpac`: **11.815.106 byte**; SHA-256'sı manifest ile eşleşti.
- `manifest.private.json`: boyut, tablo sayıları/hashes, medya özeti, migration
  ve korunması gereken şifreli alanların yalnız sayısal envanteri.
- `source-before.private.json` / `source-after.private.json`: aynı kaynak fingerprints.
- `demo-accounts.md` / `demo-dataset.json`: mevcut yerel companion dosyalarının
  kopyaları; parolalar çıktı veya Git'e yazılmadı.
- `sqlpackage-export.private.log`: başarılı export kaydı, kamuya yayımlanmaz.

`artifacts/` zaten Git-ignored; ayrıca `.bacpac`, `.dacpac`, `.bak` dosyaları başka
konuma konulsa da kazayla commit edilmemesi için `.gitignore` genişletildi.
Paket şifreli bir arşiv değildir; erişim kontrollü yerelde tutulmalıdır. BACPAC,
instance/server login yedeği veya uygulamanın Data Protection key ring yedeği
değildir. Kaynak veriyi silmek için izin sayılmaz.

### Salt-okunur envanter

| Alan | Durum |
| --- | --- |
| SQL Server / DB | 17.0.1000.7 / Ayarla ONLINE |
| Veri dosyası ayrılmış / kullanılmış | 72 MiB / 30,69 MiB |
| Log dosyası ayrılmış / kullanılmış | 72 MiB / yaklaşık 40,55 MiB |
| İşletme / kullanıcı / çalışan | 8 / 89 / 32 |
| Onaylı hizmet ilişkisi / çalışma aralığı | 96 / 4.704 |
| Randevu / yorum | 160 / 64 |
| Medya | 8 kapak + 8 galeri + 8 logo + 32 çalışan portresi |
| Medya byte'ları | 11.473.810 (yaklaşık 10,94 MiB) |
| Migration | 24; son: `20261009101811_AlignModerationCursorIndexCoverage` |
| MFA sırrı olan kullanıcı / şifreli e-posta payload'ı | 0 / 0 |
| `.test` dışı kullanıcı hesabı | 0 |

Bu baseline Azure SQL Basic'in **2 GB veri sınırına sığar**. Bu, ziyaretçi sayısı
ve performans garantisi değildir. Yeni çalışma alanlarının kapasitesi, medya
çoğaltmama, TTL ve kullanıcı/işlem sınırları ikinci pakette tasarlanmalıdır.

### Yapılan ve yapılmayan kontroller

- PowerShell AST parse, `git diff --check`, private dosyaların ignore kontrolü başarılı.
- Gerçek SqlPackage export başarılı; BACPAC checksum ve ZIP model/origin kontrolü başarılı.
- Kaynak 55 tablonun kayıt sayıları ve içerik fingerprint'leri değişmedi.
- Export transaction'ı kapandı; API/frontend kapalı kaldı.
- **Azure SQL import, restore provası, HTTP/UI/SMTP ve davranış testleri yapılmadı.**
- BACPAC modeli `Sql170DatabaseSchemaProvider`; Azure SQL uyumluluğu ve target
  import başarı iddiası yapılmaz. Hedef import/şema uyumluluğu sonraki dağıtım
  kapısıdır. Rowversion değerleri import sırasında yeniden üretilebileceğinden
  kaynak fiziksel fingerprint'ini körlemesine target'a eşit sayma.

## Paket 2 — ziyaretçiye özel demo çalışma alanı (geliştirme tamamlandı)

Mevcut tenant izolasyonu ve istemci session/cache sınırı bu özelliği sağlamaz.
Bu nedenle `codex/visitor-demo-isolation` branch'inde ayrı Portfolio DB içinde
sekiz şema yuvası, capability/TTL, EF yönlendirmesi, SQL RLS/izin/kota, JWT/hub/QR,
özel mailbox ve ziyaret sıfırlama kodu eklendi. Normal modda kapalıdır.
[Paket kaydı](visitor-demo-isolation.md) mimariyi, sınırları ve kurulum araçlarını
anlatır. Yerel DB değişmedi; yeni SQL kurulum dosyası yalnız üretildi, uygulanmadı.
Backend/SQL commit'i `5f213d7`, önyüz commit'i `a2d4855`. .NET, TypeScript,
hedefli lint, SQL syntax ve çevrimdışı web/Android/iOS paket derlemeleri başarılı.

**Canlı SQL/HTTP/UI kabulü yapılmadı.** Derleme/model/SQL syntax başarılı olsa da
ortak demo hesaplarıyla public yazma/silme erişimini **onaylı izolasyon kabulü
geçmeden açma**. Aşağıdaki tasarım şartları gelecekteki kabul kapısında doğrulanmalı:

- Kaynak baseline değişmez kalmalı; operasyonlar ziyaretçinin alanına yönlenmeli.
- Katalog, kullanıcı, kimlik/rol, takvim, medya, mesaj, yorum, randevu ve arka plan
  işlerinin tamamında çalışma alanı sınırı uygulanmalı; yalnız TenantId eklemek yetmez.
- SQL veritabanı ziyaretçi başına ücretli provision edilmemeli. Tek fiziksel DB
  içinde baseline + kontrollü çalışma alanları değerlendirilmeli.
- Medya byte'ları ziyaretçi başına gereksiz kopyalanmamalı; orijinal byte'ları
  silme/değiştirme yolu baseline'a ulaşmamalı.
- Demo hesaplarında şifre/MFA/e-posta değişiklikleri başka ziyaretçiyi etkilememeli.
  Gerçek yeni kullanıcı mailiyle fixture `.test` hesabının mail davranışı ayrılmalı.
- Kaynak fixture kimliklerini, randevu/çalışma tarihlerini veya parolaları yerelde
  yeniden üretme. Zamanla eskiyen demo takviminin davranışını ayrıca çöz.
- Başka ziyaretçinin alanına geçme ve role-switch/realtime/job sızıntıları için
  onaylı kabul kontrolü olmadan “izolasyon tamamlandı” deme.

## Yayın yapılandırması ve sonraki paket

### Paket 3 — yayın yapılandırması (geliştirme tamamlandı)

`codex/portfolio-hosting-configuration` branch'inde .NET 10 non-root container,
opt-in Production hosting/proxy/CORS/DP/health/cache sınırları, portfolio SPA
build/Vercel config ve Azure SQL/Files/Consumption Bicep şablonları hazırlandı.
Yerel DB'ye bağlantı açılmadı; kaynak kurulmadı/dağıtım yapılmadı. Statik derleme
ile runtime kabulü birbirinden ayrıdır. [Paket kaydı](portfolio-hosting-configuration.md)
parametreleri, maliyet/tek-instance sınırlarını ve sonraki onaylı sırayı açıklar.
Kilometre taşları: API `fbadc5c`, client `9cccac7`, infra `53cccb0`.

- .NET 10 Linux container, Vercel web export ve URL/CORS/HTTPS/proxy ayarları.
- Production dışı Development ortamını internete açıp owner assurance kapılarını
  atlama; ayrı ve sınırları açık public demo davranışı tasarla.
- Data Protection key ring yeniden başlatmalarda korunmalı; gizli anahtarlar hosting
  secret store'da olmalı. SMTP uygulama şifresi sohbet/Git'te tutulmamalı.
- Hangfire, API scale-to-zero olduğunda sürekli çalışmaz. E-posta/reminder/queue
  zamanlamasını açıkça tasarla; baseline üzerinde eski `jobs` kayıtlarını replay etme.
- Tek replica başlangıcı önerilir; çoklu instance backplane/durable key-ring ayrı kapıdır.
- Minimum kaynak/replica üst sınırı, workspace/media/istek sınırları ve maliyet
  uyarıları gerekir. Budget uyarısı otomatik harcama kesici değildir. Öğrenci
  spending limit kaldırılmamalı, pay-as-you-go'ya sessizce geçilmemeli.

### Paket 4 — bulut kopyası, dağıtım ve onaylı doğrulama

- Yeni Azure SQL veritabanına ayrıca onayla import; yerel Ayarla'ya import yapma.
  Azure SQL Database'e yerel `.bak` restore komutu uygulama; BACPAC veya şema +
  kontrollü veri aktarımı kullan. BACPAC import kaynak veriyi değiştirmez.
- Fiziksel baseline kopyasını ayrı tut; API worker'larını doğrudan bu baseline'a
  bağlayarak başlamadan önce ikinci paketin sınırlarını uygula.
- Snapshot'taki auth oturumları, `jobs` kayıtları ve diğer geçici state korunmuş
  yedekte kalır; gerçek bulut çalışma ortamında yeniden kullanımları ayrıca
  kararlaştırılır. Veri temizliği yalnız bulut çalışma kopyasında ve açık kapsamla.
- Azure portal target fiyat/SKU/bölge/kredi limitini kaynak oluşturma ekranında
  doğrula. DB için yaklaşık 5 USD/ay **yalnız DB** tahminidir; API, günlük,
  registry/storage/network ek kullanımını ücretsiz sayma.
- Public yayın önce erişim kontrollü doğrulama ile değerlendirilmeli. İki ziyaretçi,
  role-switch, restart ve başlangıç verisi değişmezliği onayla kontrol edilmeli.
- Kullanıcı kontrolü sonrası sadece fixture demo girişlerini yayımla; özel export,
  credential/config dosyaları ve cloud/SQL/SMTP anahtarlarını yayımlama.

## Aracı yeniden çalıştırmak

Microsoft'un resmi aracını yerel ignored klasöre kur:

```powershell
dotnet tool install Microsoft.SqlPackage --version 170.5.96 `
  --tool-path '.\artifacts\tools\sqlpackage' --source https://api.nuget.org/v3/index.json
```

Kuruluysa install komutunu tekrar çalıştırma. API ve frontend kapalıyken:

```powershell
& '.\tools\prepare-cloud-baseline.ps1' -ConfirmLocalReadOnlyExport
```

Her çalıştırma yeni timestamp/GUID klasörü üretir; eski paketlerin üzerine yazmaz.
Dosyaların gerçek import/restore başarısı bu komutla kanıtlanmaz.

## Resmî kaynaklar

- [SqlPackage export ve tutarlı kaynak](https://learn.microsoft.com/en-us/sql/tools/sqlpackage/sqlpackage-export?view=sql-server-ver17)
- [SqlPackage indirme/sürüm](https://learn.microsoft.com/en-us/sql/tools/sqlpackage/sqlpackage-download?view=sql-server-ver17)
- [Azure SQL BACPAC import](https://learn.microsoft.com/en-us/azure/azure-sql/database/database-import?view=azuresql)
- [Azure SQL Basic sınırları](https://learn.microsoft.com/en-us/azure/azure-sql/database/resource-limits-dtu-single-databases?view=azuresql)
- [Container Apps kullanım ve ücretlendirme](https://learn.microsoft.com/en-us/azure/container-apps/billing)
- [Render SMTP ve free sınırlamaları](https://render.com/docs/free#other-limitations)
- [Vercel Hobby kişisel/ticari olmayan kullanım](https://vercel.com/docs/plans/hobby)
- [Azure budget uyarısının kapsamı](https://learn.microsoft.com/en-us/azure/cost-management-billing/costs/tutorial-acm-create-budgets)
- [Azure spending limit](https://learn.microsoft.com/en-us/azure/cost-management-billing/manage/spending-limit)
