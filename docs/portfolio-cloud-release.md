# Portföy bulut yayını — paket 4 devam kaydı

## Durum — 2026-10-12

**En yeni işletim kaydı:** [Açılış performansı güncellemesi](portfolio-startup-performance.md)
aynı bulut kopyasında hazır alan havuzunu ve min 1 / max 1 API'yi içerir.
Bu belgenin eski min 0/revision/image ifadeleri paket 4'ün tarihçesidir.

**Daha yeni durum:** Kullanıcının manuel kontrolü ve ayrı public onayı sonrası
site herkese açıldı. Sabit adres, public erişim kanıtı ve güncel revision için
[public yayın kaydını](portfolio-public-release.md) esas al. Aşağıdaki korumalı
erişim ve henüz public değil ifadeleri paket 4'ün tarihsel kapanış kaydıdır.

**Bulut DB, kısıtlı gerçek API ve korumalı Vercel frontend dağıtıldı; public yayın henüz açılmadı.** Çalışma branch'i
`codex/portfolio-cloud-release`; başlangıç main `3b54e9c`.
Yerel `localhost\SQLEXPRESS/Ayarla` DB'sine yalnız ayrıca onaylanan SELECT
karşılaştırması yapıldı; bütün yerel veriler ve özel BACPAC aynen korunuyor.
Yerel DDL/DML/migration/seed/reset veya sunucu başlatma yok. Yerel API/frontend kapalıdır.

### Güncel çalışma noktası (önceki hazırlık kayıtlarından daha yeni)

- API: `https://ayarla-api-20261011.jollypebble-6ce2dbf6.swedencentral.azurecontainerapps.io`,
  yalnız onaylı test IPv4/32 ingress; real API revision `ayarla-api-20261011--0000001`.
  Consumption 0,5 CPU / 1 GiB, min 0 / max 1 replica; SQL runtime kullanıcısı
  `ayarla_demo_api`, pool sınırı 20, TLS certificate doğrulaması açık.
- Image kaynak main `5b3b88bbc38110ca56efa24334668e5875b07b9b`,
  [manuel build](https://github.com/SalihSEMET/Ayarla/actions/runs/38168563921) başarılı.
  Gerçek ACA image pull/start başarılı; kullanılan immutable digest
  `ghcr.io/salihsemet/ayarla-api@sha256:1daf0dfeb5718cf5e04f29f9181c45b128c4ae0d055b41e5ad290be042a295a2`.
- Gerçek credential-free probe, Azure Files mount'unu ve doğrudan socket
  gateway peer'larını doğruladı. Yalnız gözlenen `100.100.0.185/32` ve
  `100.100.0.42/32` proxy olarak güvenilir; genel private CIDR güveni yok.
  Kalıcı PFX/JWT/QR sırları değişmedi. Probe normal API deployment'ıyla kapandı.
- Kullanıcının **161 tekil IP için açık onayı** ile yalnız **AyarlaPortfolio**
  DB-level firewall `portfolio-api-egress-000..160` kuruldu ve tek tek doğrulandı.
  start=end; master/server-level API kuralı, geniş aralık veya All Azure yok.
  IP'ler paylaşımlı platform egress adresleridir; liste değişirse ayrıca gözden
  geçirilmeli. NAT/dedicated node/Log Analytics eklenmedi.
- Geçici server-level `portfolio-administrator` tek-IP kuralı **kaldırıldı**;
  server firewall listesinde kalan kural sayısı 0, API readiness sonrası 200.
  161 DB-level API kuralı değişmedi. Yerelden yeni SQL teşhisi gerekirse yeni
  açık geçici erişim onayı gerekir; kendiliğinden bu kuralı geri ekleme.
- Vercel staged production **READY**, deployment `dpl_HoVard8gDLARBXD9CgL5JE2V6Pnv`:
  `https://ayarla-portfolio-demo-e1v9ayquk-salihs-projects-9f34cfc7.vercel.app`.
  Exact CORS bu unique origin'e bağlı. CLI `--skip-domain` verilmesine rağmen
  `https://ayarla-portfolio-demo-salihs-projects-9f34cfc7.vercel.app` alias'ı da
  oluştu; her iki URL anonim istekte Vercel SSO'ya 302 verir, public değildir.
  Existing `all_except_custom_domains` protection korundu, custom domain yok.
  Yetkili istekle root/customer HTML ve favicon 200, no-store/nosniff doğrulandı;
  ayrıca aşağıdaki gerçek tarayıcı kontrolleri tamamlandı. Vercel'e yalnız public build değişkenleri
  ve izinli kaynaklar gönderildi; SQL/SMTP/PFX/export yok.
- İstemci `0b51b45` commit'inde yayımlanmış uyumlu dependency patch'leriyle
  düzeltildi. Audit 10 high / 1 critical / 4 moderate'dan 2 high / 0 critical /
  2 moderate'a indi (mevcut UUID istisnası dahil). node-forge, braces, sprintf-js
  dev/build yollarında kalan advisories temiz kabul edilmedi; önerilen sonraki
  sürümler registry'de 404 verdi, uydurma override veya yeni ignore eklenmedi.
- Cloud readiness 200, demo mode true, capability eksikken 409 ve exact CORS
  kontrolü geçti. İlk ziyaret POST'u 500 verdi; kabul ilk kırık sınırda durdu.
  Runtime SQL teşhisi **2760**, template satır 1296: `CREATE SECURITY POLICY`
  şema yaratılmadan batch compile'da bağlanıyordu. Başarısız transaction sonrası
  0 visit / 0 slot schema doğrulandı.
- Generator politikaları ve aynı yetki satırını nested EXEC ile sonraya bıraktı.
  v5 generated SQL hash `088658e10b646be43a9aafa0fbd1ba7a97223da08f86fc14e09789e271582171`,
  260 nested fragment syntax başarılı. `repair-portfolio-template.ps1` v4/v5
  decoded template'lerini karşılaştırıp **yalnız 43 policy + aynı grant'in
  derleme zamanının** değiştiğini doğruladı. Allocation lock altında tek
  `demo.Templates.CreateSql` kaydı güncellendi; bütün 55 baseline tablo hash'i
  işlem öncesi/sonrası aynı. Setup/import/reset yeniden çalıştırılmadı.
- Ana bulut kabulü **46 kontrolle geçti**: iki ayrı ziyaretin aynı owner/customer/
  employee hesapları; tenant seçimi; çapraz JWT reddi; profil, medya silme ve
  kayıtlı arama CRUD izolasyonu; ziyaret A'da parola kurtarma, B'de eski parolanın
  korunması; A mailbox içeriğinin B'ye geçmemesi. Bitirilen iki capability 409 ile
  reddedildi. Bütün **55 import edilmiş başlangıç tablosunun tam bulut hash'leri**
  önce/sonra aynı; bu kabul sırasında yerel SQL bağlantısı yok.
- Gerçek API replica replacement yaklaşık **64,9 saniyede** gözlendi. Yeni ve
  ready replica üzerinde eski ziyaret, medya, mailbox payload'ının çözülmesi ve
  kurtarma kodunun tüketilmesi geçti. Kalıcı key ring/PFX korunması böylece
  runtime'da doğrulandı; kısa bir health 200, restart kanıtının yerine sayılmadı.
- Ek sınır kabulü **41 kontrolle geçti**: 43 tablonun başka/boş ziyaret context'inde
  okunamaması; 43 enabled RLS policy/129 filter-block predicate metadata'sı;
  rol/refresh/QR ayrımı; header olmadan browser-style JWT WebSocket handshake'i;
  A'nın canlı chat olayı ve kaydının B'ye geçmemesi (olay dinleme penceresi 5 sn);
  sahte forwarded-header redirect ve no-store kontrolü; sekiz gerçek logo byte'ı.
  Bu metadata kontrolü her raw DML/bulk/trigger dalının ayrıca işlendiği anlamına gelmez.
  Kabul aracındaki PowerShell async `VoidTaskResult` çıkışı bastırıldı; bu araç
  hatası uygulama hatası olarak sunulmadı. Geçici DNS 11001 yalnız üç sınırlı
  denemeyle ele alınır; TLS/auth/firewall hatası veya mutasyon otomatik tekrarlanmaz.
- Test aracı her başarısızlıkta fresh private rapor yazar. Baseline karşılaştırması
  ağ yüzünden tamamlanamazsa veri bozulduğunu iddia etmez; incomplete/false olarak
  kaydeder ve public kapısını kapalı tutar. Yalnız açık 503 busy + `Retry-After: 60`
  allocation yanıtı bir kez tekrar edilebilir; timeout/500/yazma işleminde retry yok.
- Gerçek korumalı tarayıcıda Keşfet sekiz işletmeyi, Giresun filtresi beş işletmeyi
  gösterdi; detail çalışan/galeri/hizmet bölümleri açıldı. İlk yüklemede iki logo
  fallback gösterdi; aynı ziyarette reload sonrası sekiz logonun tamamı yüklendi
  (naturalWidth 512), error/warn console listesi boştu. Dosyalar eksik değildir;
  ilk geçici yükleme hatasının kesin nedeni belirlenmiş sayılmaz.
- SQL Basic'te yeni ziyaretin 43 tablo kopyası bekleme yaratabilir; eşzamanlı
  oluşturma busy 503 döndü. Bu çalışma sınırsız ziyaretçi/latency garantisi veya
  yük testi değildir. Sekiz slot kapasitesi, gerçek iki saat TTL, kota sınırı,
  admin/MFA ve bütün worker/hub akışları bu kabulde topluca test edilmiş sayılmaz.
  Genel test suite'i çalıştırılmadı. Public release için ayrı insan onayı gerekiyor.

### Paket kapanışı ve sonraki adım

Korumalı bulut kurulum/kabul paketi tamamlandı. Kanıtlar yalnız ignored ve
ACL-korumalı `artifacts/portfolio-release/20261011T182446Z-e864704c` altındadır:
`cloud-acceptance.private.json` (46), `cloud-boundaries.private.json` (41),
`cloud-restart.private.json`, `administrator-cleanup.private.json`.
Başarılı son raporlar önceki failed diagnostic dosyalarından daha yenidir;
eski hata kaydının varlığı başarılı son raporu geçersiz kılmaz.

Şimdi kullanıcı unique korumalı Vercel URL'sinde mevcut fixture hesaplarıyla
manuel kontrol yapabilir. Yeni ziyaretin başlangıç kopyası gecikebilir; beklenmiş
busy 503 veya sekiz slot sınırı için sınırsız kapasite iddiası yok. Public kapısını
kendiliğinden açma: ayrıca onayla sabit public alias/client origin/CORS koordinasyonu,
Vercel protection ve API ingress değişimi, yukarıdaki test kapsamı dışında kalan
risklerin değerlendirilmesi ve yalnız fixture girişlerinin paylaşımı ele alınacak.
Geçici yönetici kuralı geri eklenmez; yerel DB/server'lar kapalı/korunmuş kalır.

Aşağıdaki eski hazırlık/anlık durum paragrafları tarihçedir; deployment ve
acceptance için yukarıdaki güncel çalışma noktası esas alınır.

Kullanıcının bu pakette verdiği ek onaylar:

- Yalnız ayrı bulut kopyasında iki ziyaretçi, giriş/rol değiştirme, veri
  işlemleri ve restart kabul kontrolleri.
- Yalnız API kodunu içeren Linux image'ını `ghcr.io/SalihSEMET` altında
  herkese açık yayımlama. DB/export/özel ayarlar image'a veya GitHub'a yüklenmez.
- West Europe yerine **Sweden Central** kullanma. Öğrenci bölge politikası
  değiştirilmez, spending limit kaldırılmaz.
- Yalnız SQL'in doğruladığı tek public yönetici IPv4 adresine geçici firewall
  izni; kurulum bitince aynı kural kaldırılacak.
- Rowversion yeniden üretildiği için yerel başlangıç verisine bir defalık
  salt-okunur SELECT karşılaştırması. Kayıt değerleri gösterilmedi.

## Doğrulanan hesaplar / altyapı önkoşulları

- Azure CLI 2.91.0 resmi ZIP, GitHub CLI 2.102.0 checksum doğrulamalı release
  ve Vercel CLI 63.1.2 yalnız ignored `artifacts/tools` altında.
  Kimlik bilgileri ayrı ignored `artifacts/cloud-auth` veya CLI'nin güvenli
  işletim sistemi store'unda; tokenlar çıktı/komut parametresi/Git'e alınmadı.
- Azure subscription: **Azure for Students**, Enabled, spending limit **On**.
  Portal Education başlangıç kaydı: **100/100 USD**, son tarih **11 Ekim 2027**;
  kaynak kurulumundan önce görülen kullanım 0. Bu tarihsel kayıt güncel bakiye değildir.
- Subscription'ın allowed regions politikası: Austria East, Switzerland North,
  Italy North, Denmark East, Sweden Central. West Europe yasak olduğundan
  template location varsayılanı ve allowed list Sweden Central oldu.
- Sweden Central: Container Apps managed environment/container app bölge
  metadata'sında mevcut; SQL Basic subscription capabilities **Available**,
  **5 DTU / 2 GB**. SKU varlığı gerçek allocation/başarılı deployment garantisi değildir.
- Retail Prices API: SQL Database Single Basic, SKU B, Sweden Central,
  **0,161 USD/gün** (30 gün: 4,83 USD), yalnız DB. API/Files/ağ ayrıca olabilir.
- `Microsoft.Sql`, `Microsoft.App`, `Microsoft.Storage` ve
  `Microsoft.OperationalInsights` provider kayıtları başlatıldı. Provider
  kaydı Log Analytics kaynağı oluşturmaz; log storage kapalı tutulur.
- GitHub: **SalihSEMET/Ayarla private**, kullanıcının ADMIN erişimi, Actions açık.
- Vercel CLI: **salihsemet**, kişisel **Salih's projects / Hobby** scope doğrulandı.
  Başlangıç proje listesi boştu; ayrı **ayarla-portfolio-demo** projesi oluşturuldu
  (`prj_aBfln2AirFuYCq4o5WqwpCXGAtCO`, team `team_efFEkeiiIGJ5x6QEQk3VWGnC`).
  Other / Node 24.x; `apps/ayarla-client` dizinine link edildi. Protection
  `all_except_custom_domains`; deployment veya public alias henüz yok.
  Default tarayıcıda device onayı başarılı; aynı kodu ikinci
  kez girince verilen hata girişin başarısız olduğunu göstermez.

## Linux image derleme hazırlığı

`portfolio-api-image.yml` yalnız manuel `workflow_dispatch`, yalnız bu repo/main,
15 dakika timeout, `contents:read` ve job'a özel `packages:write` kullanır.
Checkout SHA resmî `v7.0.1` tag'iyle doğrulandı; checkout credential kalıcı değildir.
Sparse source + `.dockerignore` export, auth ve frontend dosyalarını build
context'ten dışlar. İşlem uygulama/DB başlatmaz ve genel test suite'i çalıştırmaz.
Timezone, non-root UID ve Linux native Skia dependency kontrolü ayrı yapılır.
GHCR token yalnız push adımında environment/password-stdin ile kullanılır.
Çıkan image mutable `latest` ile değil gerçek `@sha256` digest ile deploy edilecek.
Yeni GHCR paketinin varsayılan private erişimi otomatik public varsayılmaz;
onaylı public visibility ayrıca doğrulanmalıdır.

GitHub billing usage endpoint mevcut token scope'uyla okunamadı; kapsam
kendiliğinden genişletilmedi. Ücretli Actions planı/budget değişikliği yapılmaz.
Son main CI kaydında backend build/test ve SQL integration başarılı görünürken
**client dependency audit başarısız**: 10 high ve 1 critical raporlandı.
Bu mevcut logların salt-okunur bulgusudur; yeni test çalıştırılmadı. Public
yayından önce gerçek dependency yolları/exposure değerlendirilmelidir.

## Sıradaki kapılar

Yeni ve boş `rg-ayarla-portfolio-20261011` grubu Sweden Central'da oluşturuldu.
İlk ARM what-if, `appLogsConfiguration.destination` için string `none` değerini
reddetti; bu noktada grubun kaynak listesi hâlâ boştur. Resmî Azure CLI 2.91.0
[kaynağı](https://github.com/Azure/azure-cli/blob/azure-cli-2.91.0/src/azure-cli/azure/cli/command_modules/containerapp/containerapp_env_decorator.py)
bu seçeneği JSON `null` olarak gönderdiğinden template aynı biçime düzeltildi;
ücretli Log Analytics servisi eklenmedi. Düzeltilmiş ARM what-if **Succeeded**:
yalnız bu yeni grup içinde yedi **Create**, Modify/Delete yok. Dört provider
**Registered**. Bicep compile, workflow YAML ve PowerShell AST parse başarılıdır.

`prepare-portfolio-cloud.ps1` yalnız yeni ignored recovery/parametre/PFX dosyaları
üretir; Azure/SQL/server işlemi çalıştırmaz. CSPRNG sırlar ve RSA 3072 PFX bir kez
üretildi. Klasör ACL'si yalnız mevcut kullanıcı, SYSTEM ve Administrators;
recovery dosyaları normal commit/build context'e girmez. Devam ederken aynı
`artifacts/portfolio-release/20261011T182446Z-e864704c` dosyalarını kullan;
restart/redeploy için yeni certificate/signing keys üretme.

İlk create, SQL server/Basic DB ve Storage/Files share'i kurdu; environment storage
bağlama `ExpressEnvironmentResourceNotSupported` ile başarısız oldu. Eski API
yanıtında environmentMode görünmedi; güncel `2026-07-01` GET gerçek değeri
**Express** olarak doğruladı. Aynı isimli boş ortamı körlemesine değiştirmek
yerine yeni `ayarla-env-standard-20261011`, explicit **WorkloadProfiles** mode ve
yalnız **Consumption** profile ile hazırlanır. Dedicated node, NAT veya Log
Analytics eklenmez; SQL/Storage yeniden oluşturulmaz ve sırlar değiştirilmez.
Artık template `2026-07-01` kullanır. Yeni what-if **Succeeded** (iki Create,
mevcut SQL/Storage Deploy, Delete yok); `ayarla-standard-20261011` deployment
**Succeeded**. Güncel ARM GET: environmentMode **WorkloadProfiles**, yalnız
**Consumption**, log destination **null**. `ayarla-keys` environment storage
bağlantısı **ReadWrite** ve mevcut share'e bağlıdır. Container içindeki gerçek
mount/UID/restart kabulü henüz yapılmadı. Boş eski Express ortamı korunur.
Default domain: `jollypebble-6ce2dbf6.swedencentral.azurecontainerapps.io`.

Manuel [Linux build](https://github.com/SalihSEMET/Ayarla/actions/runs/38164238351)
**success**, kaynak SHA `fcf448977b5fb77dd296494efa0aceaf3f139c00`.
Build, non-root/timezone/native dependency ve GHCR push geçti. CLI paket scope'u
genişletilmedi. Tarayıcıda private görünürlük görüldü; kullanıcının **aksiyon
anındaki ek onayıyla yalnız API paketi Public yapıldı**, repo private kaldı.
Anonymous registry manifest GET **200**, schema v2, 9 layer doğrulandı.
Deployment image'ı:
`ghcr.io/salihsemet/ayarla-api@sha256:f2af34d778f1dfde75a1a92c7c0e0c53284caa6b9a444e1007775fa032fc06f0`.
Bu manifest erişim kontrolüdür; gerçek ACA image pull/start kabulü değildir.

`tools/import-portfolio-cloud.ps1` yalnız bu release'in exact Azure host/DB'sini
kabul eder; sealed BACPAC hash/size, TLS, Basic tier ve boş hedef kontrolleri
vardır. DacFx 170.5.96 in-process import kullanır; parola CLI argümanına gitmez.
Import re-run non-empty hedefte reddedilir; DROP/migration/seed/local SQL yok.
DNS/firewall engellerinden sonra açık tek-IP onayıyla `portfolio-administrator`
geçici kuralı kuruldu. Windows için DacFX runtime SqlClient/SNI resolver'ı
düzeltildi; **BACPAC import tamamlandı**. Import sonrası tüm fiziksel sütun
hash'ini kaynakla eşitlemek rowversion yeniden üretildiği için doğru değildir;
bu kontrolün başarısız olması importun başarısız olduğu anlamına gelmez.
**Importu yeniden çalıştırma veya hedefi silme.**

`verify-portfolio-copy.ps1` ayrıca onaylanan SELECT karşılaştırmasıyla 55 tablonun
metadata'sını, kayıt sayılarını ve bütün iş verilerini doğruladı. Yalnız
timestamp/rowversion sütunları anlamsal karşılaştırmadan ayrıldı; bu tablolardaki
diğer bütün sütunlar kontrol edildi. 7 tablonun teknik sürüm hash'i farklı;
kaynak tam hash'leri karşılaştırma öncesi/sonrası ilk manifestle aynı.
Source/cloud write operations **0**. Azure'ın yeni teknik değerleri dahil tam
hash'leri `cloud-baseline.private.json` olarak mühürlendi. Sonraki kabul kontrolleri
yalnız bu bulut mühürle karşılaştırılır; yeni yerel bağlantı gerekmez.

`setup-portfolio-demo.ps1` exact hedef/hash/SQL syntax/mühür önkoşullarını geçti;
217 dış/iç SQL fragment derlendi. Kontrol şemaları ve contained SQL kullanıcısı
yalnız bulutta tek transaction ile kuruldu. User **ayarla_demo_api**, role
**ayarla_demo_runtime** ayrı isimlidir; administrator API'de kullanılmaz.
Gerçek runtime bağlantısında `demo.CheckRuntime` geçti; kurulum sonrası 55
başlangıç tablosunun **tam bulut hash'leri değişmedi**. Ziyaretçi henüz oluşturulmadı.
Özel IP/diagnostic aynı ignored ACL-korumalı recovery klasöründedir.

Gerçek gateway peer adresini tahmin etmeden doğrulamak için credential-free
`PortfolioIngressProbe` / `ingress-probe.bicep` hazırlandı; .NET build ve Bicep
compile başarılı. Bu geçici revision normal API, SQL, auth veya worker açmaz;
IP kısıtlı ingress ile direct socket peer ve Files mount durumunu gösterir.
Henüz deploy edilmedi; yeni image build/digest gerekir. Recovery environment adı
standard ortam olarak düzeltildi; mevcut parola/signing key/PFX değiştirilmedi.

1. Provider registration tamamlanması, yeni isimler, ARM validation/what-if ve
   student limit/region/SKU doğrulaması; yalnız yeni kaynaklar.
2. Onaylı manuel image build/push; digest ve public anonymous pull doğrulaması.
3. BACPAC import, iş verisi karşılaştırması ve visitor schema/runtime principal
   kurulumu tamamlandı; yerel DB'de yalnız onaylı SELECT yapıldı.
4. Gerçek ACA gateway peer/trusted proxy CIDR, outbound SQL IP'leri, private
   kalıcı Files key ring ve secret ayarları. Restricted ingress korunur.
5. Ayrı Hobby proje, protected staged production build, exact CORS origin;
   private/export dosyaları Vercel'e gönderilmez.
6. Onaylı bulut kabulü ve baseline korunması. Sonra kullanıcı kontrolü ve
   **ayrı public release onayı**. Şu an public API yazma erişimi açılmaz.
