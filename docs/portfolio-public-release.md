# Ayarla — herkese açık portföy yayını

## Güncel durum — 2026-10-12

**Son yaşam döngüsü güncellemesi:** [Ziyaret doluluk düzeltmesi](portfolio-idle-visit-recovery.md)
`--idle-v7` API/frontend yayını, kısa hareketsizlik süresi ve doğru hata ayrımını
içerir. Kullanıcıya ait olduğu açıkça onaylanan sekiz eski ziyaret kapatıldı;
başlangıç demo verileri korundu.

**Sonraki performans güncellemesi:** [Hazır alan havuzu ve sürekli açık API](portfolio-startup-performance.md)
min 1 / max 1 `--pool-v6` revision'ını ve yeni Vercel build'ini kaydeder.
Aşağıdaki min 0, eski image/deployment ve istek içinde alan hazırlama ifadeleri
ilk public yayının tarihçesidir; güncel işletimde performans kaydı esas alınır.

Kullanıcı korumalı sürümde manuel kontrollerini tamamladı ve siteyi herkese
açmak için açık onay verdi. Public yayın tamamlandı.

**Sabit site adresi:**
[Ayarla portföy demosu](https://ayarla-portfolio-demo-salihs-projects-9f34cfc7.vercel.app).
Vercel hesabı, SSO cookie'si veya deployment bypass anahtarı gerekmez.

- Branch: `codex/portfolio-public-release`; başlangıç main `c504922`.
- Vercel: `ayarla-portfolio-demo`, `prj_aBfln2AirFuYCq4o5WqwpCXGAtCO`,
  `Salih's projects / Hobby`. Kontrol edilen aynı production deployment
  `dpl_HoVard8gDLARBXD9CgL5JE2V6Pnv` **READY** durumunda promote edildi;
  yeniden build veya dependency değişikliği yapılmadı. Sabit alias bu deployment'a
  bağlı; yalnız bu projenin SSO deployment protection ayarı kaldırıldı.
  Git otomatik deployment'ı kapalı kalır. Repo görünürlüğü değiştirilmedi.
- API:
  `https://ayarla-api-20261011.jollypebble-6ce2dbf6.swedencentral.azurecontainerapps.io`.
  Yalnız `acceptance-0` ingress kısıtı kaldırıldı; HTTPS-only erişim public.
  CORS, `PortfolioHosting__ClientOrigin` ve e-posta link origin'i yukarıdaki
  **tek sabit site origin'ine** eşitlendi. Eski unique preview origin'i CORS'ta
  tutulmadı; wildcard eklenmedi.
- Yeni API revision `ayarla-api-20261011--0000002`, Healthy, tek aktif replica.
  Önce eski `--0000001` deactivate edildi; inactive ve **0 replica** görülmeden
  yeni adres ayarları uygulanmadı. Bu bakım geçişinde eski süreç/worker ile
  yeni süreç eşzamanlı çalıştırılmadı. Mevcut lease kayıtları silinmedi; bakım
  sırasında bağlantı kesintisi olabilir. Kesintisiz rolling deploy garantisi yok.
- Image değişmedi:
  `ghcr.io/salihsemet/ayarla-api@sha256:1daf0dfeb5718cf5e04f29f9181c45b128c4ae0d055b41e5ad290be042a295a2`.
  Consumption, 0,5 CPU / 1 GiB, min 0 / max 1 replica ve Single mode korunur.
  Secret referansları, JWT/QR/PFX değerleri, kalıcı key ring, proxy güven listesi,
  scale, mount ve probe ayarları değiştirilmedi. Secret listeleme/rotasyon yok.
- **SQL public erişime açılmadı.** Server firewall kural sayısı tekrar **0**
  görüldü. Önceki onaylı 161 tekil **DB-level** API egress kuralına dokunulmadı;
  All Azure, geniş IP aralığı, NAT veya yeni yönetici erişimi eklenmedi.
- Yerel `localhost\SQLEXPRESS/Ayarla` DB'sine bağlantı açılmadı; DROP, migration,
  import, seed/reset veya veri düzenleme yapılmadı. Yerel API 5165/frontend 8081
  kapalı kaldı. Bulut başlangıç fixture'ı yeniden oluşturulmadı.

## Public yayın kanıtı

Yalnız yayın adresi/erişim değişiminin **25 kontrollük** dar kapsamlı smoke'u geçti;
genel uygulama test suite'i veya yük testi çalıştırılmadı.

- Cookie/Vercel auth/bypass olmadan root, `/discover`, `/sign-in`,
  `/customer/favorites` SPA shell: 200 ve no-store; favicon: 200, image.
- Public API readiness: 200, no-store; demo mode enabled.
- Capability olmadan discovery: 409. Public HTTPS erişimi kimlik doğrulama,
  tenant veya ziyaret bağlamı kontrollerini kaldırmaz.
- Sabit site için CORS preflight: 204 + exact origin. Yabancı origin ve eski
  unique preview origin'ine CORS allow header verilmedi.
- Bir geçici public ziyaret: 8 işletme, Giresun filtresinde 5; sekiz logonun
  gerçek image byte'ları 200 ve no-store. Fictional fixture owner girişi ve
  tenant context'li dashboard isteği başarılı. Bu ziyaret sonunda kapatıldı;
  kapatılan capability yeniden kullanıldığında 409 verdi.
- Gerçek tarayıcıda sabit public origin'den ilk ziyaret kendiliğinden hazırlandı;
  Keşfet 8 işletme gösterdi. Sekiz logo complete/naturalWidth 512; warn/error
  console listesi boş. Giresun filtresi 5 işletme gösterdi. Vercel giriş ekranı yok.
- Önceki kısıtlı kabulde 46 + 41 kontrol, iki ziyaret izolasyonu, parola/QR/chat
  sınırları, gerçek restart ve 55 baseline tablo hash'i doğrulanmıştı. Bu public
  adımında yeni baseline hash karşılaştırması için SQL firewall tekrar açılmadı;
  önceki kanıtın kapsamı [kısıtlı kabul kaydında](portfolio-cloud-release.md).

Özel kanıtlar aynı ignored/ACL-korumalı
`artifacts/portfolio-release/20261011T182446Z-e864704c` altında:
`public-api-before.private.json` (geri dönüş ayarları, secret **referansları**),
`public-api.private.json` ve `public-smoke.private.json`.
Token, JWT, hesap parolası, BACPAC veya secret değeri commit'e konulmaz.

## Demo davranışı ve kullanım sınırları

Ziyaretçi fixture hesaplarıyla giriş yapabilir; işlemler yalnız kendi ziyaret
kopyasında kalır. Sekme kapatma/yeni ziyaret uygulamanın mevcut capability
yaşam döngüsünü kullanır; farklı ziyaretçinin kopyası etkilenmez. En fazla
2 saatlik lease, 8 slot ve mevcut satır/medya kotaları korunur. Gerçek kişisel
bilgi veya gerçek hesap parolası girilmemeli.

**Gerçek SMTP/push gönderilmez.** Doğrulama ve parola kurtarma mesajları
ziyarete özel **Demo e-posta kutusu** üzerinden incelenir. Gmail sırları
yayımlanmadı; halka açık demo adına gerçek adreslere posta gönderilmez.

API min replica 0 nedeniyle ilk açılış gecikebilir. SQL Basic üzerinde 43
tabloluk ziyaret kopyası ek bekleme yaratır; doluluk/busy için 503 ve
`Retry-After: 60` beklenen bir sınırdır. Sınırsız eşzamanlı kullanım, gerçek
iki saat TTL yük testi veya bütün uygulama akışlarında hata yok garantisi verilmez.
Scale-to-zero sırasında realtime/worker bildirimleri gecikebilir.

Öğrenci spending limit açık kalır; PAYG yükseltmesi, Log Analytics, ücretli
dedicated profile, cron/ping ile sürekli uyanık tutma veya yeni ücretli hizmet
eklenmedi. Azure kredi/kullanımı manuel takip edilmeli; bu adım güncel kalan
bakiye veya kesin ücretsiz kullanım garantisi vermez.

## İşletim / güvenli devam

`publish-portfolio-api.ps1` yalnız bu exact release'e ait, aşamalı ve onay
switch'li araçtır. Private snapshot varsa Prepare tekrar çalışmaz; yanlış
origin/revision/image/scale/secret reference durumunda public kapısını açmaz.
`verify-public-portfolio.ps1` doğrudan SQL'e bağlanmadan tek geçici ziyaretle
dar public smoke yapar; mevcut raporu körlemesine değiştirmez.

Yeni revision gerektiğinde bakım planı uygula: yeni istekleri kısıtla,
eski süreci deactivate et ve sıfır replica doğrula; sonra yeni revision'ı
aç. Aktif ziyaretleri kendiliğinden topluca silme. Tek instance/backplane
sınırları geçerli; kesintisiz rollout veya ikinci worker ekleme ayrı iştir.

Public yayını geri kapatmak gerekirse yalnız bu Vercel projesinin SSO koruması
ve private snapshot'taki exact API tester /32 kısıtı geri alınır. DB, export,
fixture verileri, SQL firewall ve signing/PFX anahtarları değiştirilmez.
Yerel SQL teşhisi için önce ayrıca yeni tek-IP erişim onayı alınmalıdır.

GitHub repo'sunu Public yapma veya LinkedIn/GitHub paylaşımı bu yayın
adımında yapılmadı. Paylaşılacak hesaplar yalnız mevcut fictional demo
girişleridir; cloud yönetim hesapları/parolaları veya BACPAC asla paylaşılmaz.
Bu adım main'e normal merge/push sonrası kapanır; sonraki işe yeni talimat gerekir.

API revision bakım davranışı için
[Azure revision yönetimi](https://learn.microsoft.com/en-us/azure/container-apps/revisions-manage)
esas alındı. Vercel deployment/CLI yönergeleri hedef doğrulaması, aynı sürümü
yeniden derlemeden promote etme ve yalnız projeye özel protection değişimini
yönlendirdi; doğrulama yönergesi public tarayıcı → API → veri → ekran sınırlarını
dar yayın akışıyla kontrol etmeyi yönlendirdi.
