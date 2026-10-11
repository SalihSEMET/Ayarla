# Adım 10 — Güncel devam notu (2026-10-11)

## En yeni paket — yayın yapılandırması (2026-10-11)

Kullanıcı paket 3'ü onayladı. `codex/portfolio-hosting-configuration` branch'i,
başlangıç main `94989bf`. API .NET 10 non-root Linux Dockerfile; opt-in Production
hosting, proxy allow list, exact HTTPS CORS, Azure SQL pool/TLS, persistent ve
PFX-protected DP key ring, live/ready probe ve API no-store ayarları hazır.
Önyüz yalnız portfolio build'de SPA; Vercel fallback/favicon/security header'ları
ve kapalı automatic Git deployment. Yeni West Europe SQL Basic/Files/Consumption
Bicep şablonları derlendi, **uygulanmadı**.
Kilometre taşı commit'leri: `fbadc5c` API/container, `9cccac7` Vercel client,
`53cccb0` Azure şablonları.

[Hosting paket kaydı](portfolio-hosting-configuration.md) güncel devam sırasıdır.
Yerel Ayarla DB'sine bağlantı/DML/import/migration/reset yok. API/frontend kapalı;
bulut kaynağı, image upload, Vercel deployment, gerçek e-posta/push ve uygulama
testleri yok. Statik build/type/lint/Expo export/ARM compile tamamlandı; Docker
makinede yok, Linux image ve runtime davranış doğrulanmadı.

Paket sonunda İngilizce commit, branch push, normal main merge/push ve uzak SHA
kontrolü yapılır. **Sıradaki paket 4 için yeni onay bekle.** Kaynak oluşturma,
import, secrets aktarımı ve erişim kontrollü izolasyon kabulü bu onayın kapsamı
değildir. Maliyet/credit/spending limit, private key-ring recovery, outbound SQL
IP ve gerçek ingress proxy CIDR kabul kapılarını atlama. Yerel DB asla hedef değil.

## Önceki paket — ziyaretçi izolasyonu (2026-10-11)

Kullanıcının “Onaylıyorum” talimatıyla paket 2 geliştirmesi
`codex/visitor-demo-isolation` branch'inde tamamlandı (başlangıç main `a2cc16e`).
Kod kilometre taşları: backend/SQL `5f213d7`, önyüz `a2d4855`.
[Ziyaretçi izolasyonu kaydı](visitor-demo-isolation.md) bütün kapsamı, statik
kontrolleri, eksik canlı kabulü ve kurulum önkoşullarını içerir.

- Ayrı `*Portfolio` DB'de sekiz şema yuvası; iki saat lease/capability; bütün 43
  uygulama tablosu, SQL RLS/izin/kota ve immutable medya referansları.
- Ziyaretçi JWT, hub scope/group/presence, QR ve şifreli token amaçları; demo
  arka plan işleri, gerçek SMTP/push kapalı, özel demo e-posta kutusu.
- Sekmeye özel sessionStorage, normal yenilemede aynı ziyaret, Yeni ziyaret
  reseti; sekme restore/çoğaltma istisnası belgede açıklanmıştır.
- Normal mod kapalı varsayılandır; yerel Ayarla DB'sine BAĞLANILMADI. DROP,
  migration, seed, import, DML veya gerçek SMTP/push yok. BACPAC korundu.
- SQL üreticisi bağlantı açmadan DDL çıkardı; son ignored dosya
  `artifacts/demo-schema/visitor-isolation-v4.sql`. **Uygulanmadı**; v1/v2/v3
  taslakları kullanma. Tracked `control-plane.sql` doğrudan yürütme girdisi değildir.
- API/üretici build, TypeScript, hedefli ESLint, sekiz EF model mapping'i ve
  217 iç/dış ScriptDom syntax fragment'i başarılı. Çevrimdışı Expo web/Android/iOS
  export da başarılı (111 web route ve native Hermes bundle; cihaz testi değil).
  Runtime uygulama testleri
  çalıştırılmadı; public yayın için ayrı ortamda onaylı kabul şarttır.

**API/frontend kapalı; Azure/Vercel kaynak veya yayın yok.** Paket 2 teslimi
İngilizce Conventional Commits, branch push, normal main merge/push ile tamamlandı.
Sonrasında paket 3 yukarıda kaydedilen yeni kullanıcı onayıyla geliştirildi.
Güncel sıradaki iş paket 4'tür; yeni onay olmadan başlama. Test onayı veya
bulut kaynak/import onayını kendiliğinden varsayma. Yerel `Ayarla` DB'sine hiçbir
şekilde reset/migration/seed uygulama. Aşağıdaki açık runtime/PID ifadeleri tarihçedir.

## Önceki paket — portföy demosu ve baseline koruma

Kullanıcı mevcut verilerin korunarak internette demo yayınını istedi ve
Vercel + Azure Container Apps + Azure SQL planını onayladı. İlk küçük paket
`codex/cloud-baseline-preservation` branch'inde yerel DB'yi değiştirmeden özel
BACPAC export/manifest hazırladı. 55 tablonun kayıt sayıları ve içerik hash'leri
export öncesi/sonrası aynı; tüm medya ve demo giriş dosyaları korundu.

**API/frontend kapalı, bulut kaynağı veya yayın yok.** Güncel kurallar, ölçülen
boyut/sayılar, özel paketin yeri ve sıradaki ziyaretçi izolasyonu işi
[portföy yayın devam notunda](portfolio-demo-deployment.md) bulunur. Buradaki
açık runtime/PID ve halka açılmama ifadeleri daha eski tarihçedir. Bu ilk paketi
normal main merge/push ile `a2cc16e` main'e aktarılmıştır. Bu bölümdeki ikinci
paket bekleme ifadesi tarihçedir; güncel durum üsttedir.

## Güncel takip paketi — açık favicon bağlantısı ve yeniden başlatma

Kullanıcı yenilemeye rağmen Expo ikonunu gördü ve API/frontend yeniden başlatma
istedi. Dar kapsamlı favicon kontrolünde ICO zaten yeni Ayarla logosuydu;
geliştirme HTML'inde açık favicon bağlantısı yoktu. Yalnız yeniden başlatmak bu
eksikliği değiştirmedi. `codex/explicit-versioned-web-favicon` branch'inde web-only
`src/app/+html.tsx` ile `/favicon.ico?v=ayarla-brand-v1` bağlantısı eklendi.
Renderer aynı PNG'den Expo ile `public/favicon.ico` da üretir; static export'un
ikinci otomatik ikon eklemesini önler. [Paket kaydı](ayarla-browser-favicon.md)
kanıt ve kapsamı içerir. Kod commit'i `a4ce6d5`.

TypeScript ve hedefli lint başarılı. Yeniden açılan frontend HTML'inde tek
sürümlü ikon bağlantısı ve bu URL'den sunulan dosyanın doğru SHA-256'sı görüldü.
Genel uygulama/oturum/SMTP/tarayıcı kabul testleri çalıştırılmadı. Kullanıcı manuel
sekme kontrolü yapacak. DB ve kayıtlı sırlar değiştirilmedi.

**API ve frontend açık.** API gerçek PID **584**, launcher **34788**; frontend
**24900**. API logları `artifacts/runtime/media-manual-api-20261011-160946.*.log`,
frontend `artifacts/runtime/versioned-favicon-frontend-20261011-161455.*.log`.
Gelecekte kimlik ve portları tekrar doğrula; eski PID'leri körlemesine kullanma.
Normal merge/push ile main'e aktar, sonra dur; son teslim veya yeni adıma geçme.
Aşağıdaki açık/kapalı ifadeleri ve PID'ler önceki teslimlerin tarihçesidir.

## Önceki küçük paket — tarayıcı sekmesinde Ayarla simgesi

Kullanıcının yalnız sekme logosu isteği `codex/ayarla-browser-favicon` branch'inde
tamamlandı. Varsayılan Expo favicon'u mevcut yeşil/beyaz/amber `BrandMark` ile
değişti; [paket kaydı](ayarla-browser-favicon.md) renderer ve metadata kanıtını
içerir. Expo favicon dönüştürmesi 16/32/48 piksel ICO olarak başarılı; canlı
tarayıcı/HTTP veya uygulama testi yapılmadı. Native uygulama ikonları bu kapsamda
değişmedi. DB ve sırlar korunmuştur.

**API ve frontend manuel kontrol için açık.** API gerçek PID 35532, launcher
15172; yalnız frontend temiz cache ile yeniden açıldı, yeni PID 17700. Önceki
26760 PID'si kapatıldı. Gelecekte PID/port/süreç kimliğini yeniden doğrula.
Yeni frontend logları `artifacts/runtime/favicon-frontend-20261011-155905.*.log`.
Main'e normal merge/push sonrası dur; yeni talimat veya son teslim yetkisini
bekle. Aşağıdaki kapalı/açık ifadeleri önceki teslim anlarının tarihçesidir.

## Önceki ek paket — responsive fotoğraflar, logolar ve çalışan portreleri

Kullanıcının beş maddelik görsel düzenleme talimatı
`codex/responsive-marketplace-media` branch'inde tamamlandı.
[Paket kaydı](responsive-marketplace-media.md) nedenleri, kapsamı ve yedeği anlatır.
Masaüstü galeri içerik genişliğine göre iki sütun; mobilde tek sütun. Fotoğraflar
sabit yükseklikte kırpılmaz, kapak önce gelir. Keşfet'teki harfli görseller hata
değil önceki demo monogramlarıydı; sekiz sembollü logo ile yenilendi. 32 çalışanın
ayrı kurgusal AI portresi eklendi. Gelecekteki seed de yeni görselleri kullanır.

Yerel DB DROP/reset **yapılmadı**. Doğrulanmış COPY_ONLY/CHECKSUM yedeği sonrası
yalnız 40 eski demo medya kaydı yeni ID'li görsellerle değişti. 89 hesap, parolalar,
8 işletme, 32 çalışan, 96 hizmet ilişkisi, 4.704 çalışma aralığı, 160 randevu ve
64 yorum korundu. Demo giriş dosyası aynı: `artifacts/runtime/demo-accounts.md`.
Gmail/User Secrets değişmedi; gerçek e-posta/push gönderilmedi.

TypeScript, hedefli ESLint, Release seeder build ve offline web/Android/iOS
bundle export başarılı. NuGet audit erişim uyarısı var; uygulama hatası değildir.
Bu pakette HTTP/tarayıcı/SMTP/davranış testleri çalıştırılmadı.

**API ve frontend kapalı.** Main'e normal merge/push sonrası dur ve kullanıcının
yeni talimatını bekle. Kendiliğinden sunucu, yeni test veya son teslim düzeni
başlatma. Sonraki açılış istenirse frontend'i güncel main kaynakları ve temiz
Metro cache ile aç; geçmiş PID'leri körlemesine kullanma. Aşağıdaki açık/kapalı
ifadeleri önceki paketlerin tarihçesidir.

## Önceki ek paket — ayrıntılı yerel demo veritabanı

Kullanıcının açık reset/demo/manuel kontrol talimatıyla
`codex/development-showcase-dataset` branch'inde yerel Ayarla DB'si checksum
yedeği sonrası sıfırlandı; 24 migration yeniden uygulandı. 5 Giresun ve
Ankara/İstanbul/İzmir'de birer işletme olmak üzere 8 kurgusal işletme, 32 çalışan,
96 onaylı hizmet ilişkisi, 16 fotoğraf, 8 logo, 160 randevu, 64 yorum ve 4.704
tarihli çalışma aralığı eklendi. [Paket kaydı](development-showcase-dataset.md)
yedek yolunu, kapsamı ve giriş dosyasını açıklar. Eski hesaplar silindi; bu
işleme özel yetki gelecekte tekrar reset yapma yetkisi değildir.

Demo parola ve hesaplar Git dışında `artifacts/runtime/demo-accounts.md` içinde;
genel müşteri `musteri@ayarla.test`. Gmail sırrı değişmedi, gerçek e-posta/push
gönderilmedi. Geniş davranış testleri yapılmadı; build ve DB metadata/tutarlılık
kontrolleri yapıldı. Seeder build'inde NU1900 audit-ağı erişim uyarısı var.

Kullanıcının isteğiyle **API ve frontend manuel kontrol için açık bırakıldı**;
5165 API PID 11080 (launcher 41260), 8081 frontend PID 42504. PID'leri gelecekte
yeniden doğrula. Frontend CI modunda reload kapalı; UI değişikliği olursa kullanıcı
talimatı kapsamında güncel kaynaklarla temiz cache başlangıcı yap.
Main'e normal merge/push sonrası dur, yeni talimatı bekle. Aşağıdaki önceki
paketlerin kapalı/açık veya gerçek DB korunmuş ifadeleri tarihçedir.

## Güncel ek paket — Keşfet, Ayarla ve Geri

Kullanıcının API/frontend kapatma, marka bağlantısı, Keşfet doğrulama ve alt
sayfa geri dönüş isteği `codex/discovery-brand-back-navigation` branch'inde
tamamlandı. [Paket kaydı](discovery-brand-back-navigation.md) kapsamı ve kanıtı
anlatır. 41 hedefli istemci testi, 2 SQL/HTTP entegrasyon senaryosu, tarayıcı
kontrolü, TypeScript/lint ve offline web/Android/iOS export başarılı.

Keşfet'te görünmeyen gerçek işletme pending/onay bekliyor; yedi günü 24 saat
açık kaydı mevcut. Saat kaydı yayın onayı değildir. Durum özet ve ayarlara
eklendi; yayın/güvenlik kuralı veya gerçek DB değiştirilmedi. Otomatik onay,
yönetici hesabı oluşturma, DB reset, migration ya da gerçek e-posta yok.

**API ve frontend kapalı**; geçici browser fixture API'si de durduruldu ve
test DB'leri temizlendi. Paket main'e normal merge/push sonrası dur; yeni
talimatı bekle. Son teslim düzenine veya yeni teste/sunucuya kendiliğinden
başlama. Aşağıdaki önceki paketlerin açık/kapalı ve test ifadeleri tarihçedir.

## Önceki ek paket — müşteri favorileri ve ayarlar

Kullanıcının manuel kontrolündeki iki arayüz isteği
`codex/customer-favorites-navigation` branch'inde tamamlandı:
işletme ayarlarında buton aralığı; panelde Keşfet altında ayrı, sunucuda
kişiye özel ayrıntılı filtrelenen Favorilerim; koleksiyonda yalnız Geri.
[Paket kaydı](customer-favorites-navigation.md) kapsam ve statik kontrolleri
anlatır. Yeni davranış testleri yalnız taslaktır; çalıştırılmadı.
API/frontend kullanıcının manuel kontrolü için **açık** bırakılır; aşağıdaki
kabul kapanışındaki “kapalı” ifadesi o kapanış anının tarihçesidir.
Main'e gönderildikten sonra yeni talimatı bekle; son teslim düzenine geçme.

## Son kullanıcı talimatı — geliştirme sonrası kabul

Kullanıcı son teslim düzenini erteledi ve ilk üç kabul aşamasını birlikte
onayladı. İşlev testleri, gerçek web/tek-instance sentetik yük kontrolü ve
bulgu düzeltmeleri tamamlandı; [güncel kabul kaydı](post-development-acceptance.md)
sonuçları ve branch'leri içerir. .NET 684, native-preset 356, web 4 ve opt-in
yük 1 test geçti. Gerçek DB/sırlar korundu, API/frontend kapalı.
Son teslim/portföy çalışmasına veya yeni teste/sunucuya **başlama**; kullanıcı
talimatını bekle. Aşağıdaki geliştirme kapanışındaki “yerel test yok/yasak”
ifadeleri o tarihteki tarihçedir; bu onaylı kabul çalışmasını tanımlamaz.
Gerçek cihaz/SMTP gelen kutusu/çoklu-instance/büyük veri plan ölçümü geçmiş
sayılmaz. Test yasağı başka bir gelecekteki kapsam için otomatik kaldırılmaz.

## Tarihçe — 10. adım geliştirme kapanışı

Kullanıcı 2026-10-09'da **“Tamamdır 10.adım için onay veriyorum”** dedi.
10. adım aynı `codex/step-10-scale-performance` branch'inde geliştirme olarak
tamamlandı. Aşağıdaki 2026-10-08 kesinti kaydı **tarihçedir**, güncel durum değildir.
O bölümdeki “migration uygulanmadı/paket yarım” ifadeleri artık geçerli değildir.

- SQL cursor/v1, bounded UI, moderation batch/evidence, scope reset ve discovery
  TVF kaynakları tamamlandı. v2'ye nested alias/yanıltıcı header verilmez.
- API/mobile uyumluluk politikası, disabled strict analytics sözleşmesi ve
  tek-instance/yük/bağlantı kabul planı eklendi. Collector/ödeme/ücretli servis yok.
- Önemli commit'ler: `998be5f` routing/batch/SQL specs, `f047776` sözleşme/politika/
  SQL batch-collation düzeltmesi, `22ef130` A→B→A sayfa reset, `df4d4b7` archived
  moderation kararlarını koruyan index coverage. Kapanış doküman commit'i ve
  normal main merge ayrı; kesin main SHA son teslim mesajı/uzak ref'ten okunur.
- DB `localhost\SQLEXPRESS` / `Ayarla`, Windows auth. SQL varsayılan backup
  dizininde `Ayarla_before_scale_20261009_1022.bak` COPY_ONLY/CHECKSUM başarılı.
  Restore testi yapılmadı. Gerçek hesap **2**, işletme **1** korundu.
- Son uygulanan migration `20261009101811_AlignModerationCursorIndexCoverage`;
  öncesinde `20261008111435_AddScaleQueryIndexes` ve
  `20261009100431_AddModerationCursorIndexes`. Yeni migration'lar uygulanmıştır;
  yeniden oluşturma veya DB reset/drop yapma.
- Metadata: inline TVF, 2 persisted Turkish computed sütun, 12 etkin yeni index;
  moderasyon 3 index unfiltered (archived görünürlük korunur). Model pending yok.
- Final Release solution/test assembly build 0 uyarı/0 hata; TypeScript, ESLint,
  web/Android/iOS offline export başarılı. Bunlar davranış testleri değildir.
- Yerel test **yok**: dotnet test/Jest/verify/HTTP/UI/SQL fixture/SMTP/yük çalışmadı.
  API/frontend açılmadı; 5165/8081 dinleyici kontrolünde boş. E-posta sırrı/config
  değişmedi, gerçek e-posta yok. GitHub otomatik CI sonucu görülmeden başarı denmez.
- Limit kapanış okuması %62 kullanılmış / %38 kalan; yalnız o anki gözlem.

## Geliştirme kapanışında kaydedilen sonraki sıra (tarihçe)

1. Git durumu/uzak main ve bu notun güncel bölümünü oku; kullanıcı değişikliklerini
   koru. Geliştirme paketi yeniden başlamaz; 7. adım eğitim kararıyla atlanmıştır.
2. **Testler ve sunucular için yeni açık kullanıcı talimatı gerekir.** Ana adımların
   bitmesi kendiliğinden test yasağını kaldırmaz. Kullanıcı manuel kontrol isterse
   yalnız API/frontend başlat; kapsamlı test izni verilmeden fixture/SMTP çalıştırma.
3. Toplu kabul için [ölçek kabul planı](scale-acceptance-plan.md) ile daha önceki
   paketlerin ertelenmiş oturum/booking/queue/QR/inbox/e-posta/media/cihaz
   senaryolarını sıraya koy. Synthetic isolated DB; gerçek hesapları silme.
4. Hata düzeltme gerekirse ayrı `codex/` branch, önemli İngilizce Conventional
   Commit, tamamlanınca normal main merge/push/uzak SHA doğrulama ve durma.
5. Public launch/paid infra/collector/ödeme yeni kapsam kararı olmadan eklenmez.

Tam kapsam ve kanıt: [10. adım kaydı](step-10-scale-performance.md),
[API politikası](api-compatibility.md), [ürün olayı sınırları](product-analytics-contract.md).

---

# Arşiv: 2026-10-08 kesinti kaydı

## Durum ve kullanıcı talimatı

2026-10-08: Kullanıcı **“kendine bir devam notu bırak ve bu adımı sonlandır sonra
devam edicez”** dedi. Geliştirme bu noktada durduruldu. Bu, 10. adımın tamamlandığı
anlamına gelmez; aynı pakete sonraki kullanıcı talimatıyla devam edilecek.

- Repo: `C:\Users\semet\Software\Ayarla`
- Çalışma branch'i: `codex/step-10-scale-performance`
- Son tamamlanmış main: `a070a7e` (9. adım).
- 10. adım plan commit'i: `13fba47`.
- Cursor/v1 geliştirme commit'i: `5964a02`.
- Bundan sonraki checkpoint SQL taslağı ve bu notu içerir; kesin SHA son teslim
  mesajı ve `git log` ile doğrulanır. **10. adım main'e merge edilmedi.**
- API/frontend kapalı. Son dinleyici kontrolünde 5165/8081 için kayıt yoktu.
- Gerçek `Ayarla` DB değiştirilmedi; hesaplar ve Gmail ayarları korundu.

## Çalışma kuralları

- Her ana adım ayrı `codex/` branch'i. Bu yarım adım için yeni branch açma;
  uygunluğu `git status` ve uzak referanslarla inceleyip mevcut branch'i kullan.
- Önemli parçalarda İngilizce Conventional Commit. Paket gerçekten bitince
  branch push, normal main merge/push, uzak SHA doğrulaması ve durma.
- Yerel davranış, HTTP/UI, cihaz, SMTP, SQL entegrasyon ve yük testleri **yasak**;
  eski hata prompt'larına özel izinler bu tura taşınmaz. Test spesifikasyonu
  yazılabilir, çalıştırılamaz. GitHub CI bu yasağın dışındadır; sonucu bilinmiyor.
- Build, TypeScript, lint, export, EF model ve SQL metadata incelemesi izinlidir.
  Bunlar davranış testi başarısı olarak anlatılmaz.
- Sunucuları kullanıcı istemeden açma. DB reset/drop yapma; gerçek migration
  öncesi SQL yedeği al. Yeni bir e-posta gönderme veya sırları çıktı/repoya koyma.
- Proje eğitim/portföy içindir; 7. paket kullanıcı tarafından atlandı, tamamlanmış
  sayılmaz. Ücretli servis, halka açık dağıtım veya ödeme entegrasyonu ekleme.
- Subagent/delegasyon için açık talimat yok; kendiliğinden başlatma.
- Client değişikliğinden önce `apps/ayarla-client/AGENTS.md` ve oradaki exact
  Expo 57 dokümanını oku. Bu turda okundu; yeni turda talimatı yeniden kontrol et.

## Geliştirilen parçalar

1. `CursorPageRequestDto` (1–100, varsayılan 30), `CursorPageDto<T>` ve
   `KeysetPagination`: timestamp + GUID ile descending seek, pageSize+1 lookahead,
   sürüm/kapsam hash'i içeren base64url cursor. Cursor bir yetki belgesi değildir;
   sorgular önce tenant/müşteri/yayın yetkisine göre daraltılır. GUID sıralamasını
   SQL Server yapar; .NET bellek sırasının aynı olduğunu varsayma.
2. Yeni `/page` endpoint'leri: dashboard appointments, public business reviews,
   platform-admin businesses, chat conversations, admin/trust-center reports.
   CancellationToken yeni DB liste sorgularına iletilir. Admin araması SQL'dedir;
   sayfadaki işletmelerin çalışan/randevu/gelir özetleri yalnız o sayfa için alınır.
   Moderasyon kanıtı/itiraz erişimi önceki kurallarla korunur. Eski array endpoint'leri
   uyumluluk için korunur; bazılarının hâlâ sınırsız olması bilinçli geçiş borcudur.
3. `useCursorList` + `CursorPageControls`: tek sayfada en fazla 30 kayıt, önceki/
   sonraki/başa dön; scope/filtre değişince ilk sayfa, eski placeholder veri yok.
   Hassas query key'ler session kökleri altında. Admin aramasında açık “Ara” aksiyonu.
   Dashboard conflict yenilemesi artık aktif cursor query key'ini kullanır.
   Konuşma mesaj geçmişindeki mevcut timestamp+messageId cursor değiştirilmedi.
4. `ApiV1RouteConvention`: legacy controller route'larına `/api/v1/...` alias,
   aynı action/authorization/rate-limit metadata. Mevcut istemcinin eski API çağrıları
   çalışmaya devam eder; yeni sayfa çağrıları explicit v1 kullanır. Hubs aynı kalır.
   Uyumluluk header middleware'i ve CORS expose listesi eklendi. Askıya alınan
   hesabın v1 kurtarma/itiraz erişimi normalize edilir; GET reports/page izinli,
   operasyonlar ve yeni şikâyet POST'u bu istisnadan yararlanamaz.
5. SQL discovery taslağı:
   - `DiscoveryOpenFilter` yalnız distinct zone ID'lerini alır; aday işletme ve
     bütün saatlerini belleğe almaz. Zone başına local date + Windows timezone
     eşlemesiyle SQL TVF `EXISTS` ve aktif özel kapanış `NOT EXISTS` üretir.
   - `ops.DiscoveryOpenAt` inline TVF bugünün ve önceki günün gece taşmasını
     hesaplar; en fazla iki yerel aralığı birleştirir; UTC'ye çevirip `[start,end)`
     uygular. DST overlap SQL'in erken offset seçimiyle, gap ise round-trip
     kontrolüyle fail-closed tasarlanmıştır. **SQL davranışı henüz denenmedi.**
   - `SearchCity`/`SearchDistrict` persisted computed Turkish_100_CI_AI alanları
     ve indeks; şehir/ilçe eşitliği bu sütunları kullanır. Alt-dize metin araması
     hâlâ residual `Contains`; full-text kuruldu veya performansı ölçüldü denmez.
   - Discovery offset sayfası 1–1000 ile sınırlandı (çarpım taşması/çok derin offset).
   - Cursor, public yorum, chat mesaj, timezone ve özel kapanış indeksleri eklendi.
     Genel availability indeksi korunur; closure için ayrı filtered indeks vardır.
   - Keyless TVF sonucu için ortak entity default-ID döngüsü `Id` özelliği olmayan
     tipleri atlar; audit/history ID default'ları korunur.

## Veritabanı: henüz uygulanmamış migration

- Kaynak: `20261008111435_AddScaleQueryIndexes` (+ designer/snapshot).
- Son gerçek uygulanan migration: `20261008104047_AddMarketplaceExperience`.
- Step 10 yedeği **henüz alınmadı**, migration **uygulanmadı**.
- Migration TVF, 2 derived sütun ve indeksler ekler. Redundant eski customer FK
  indeksi yeni customer/last-message/id indeksiyle değişir. Kullanıcı satırı silmez.
  `Down` yalnız türetilmiş sütun/indeks/fonksiyonu kaldırır; eski uygulama/model
  sürümüyle koordineli rollback gerekir. Migration uygulanmadan discovery'nin yeni
  koduyla sunucuyu açma: function/computed column eksik olur.
- SQL script üretildi: ignored `artifacts/step-10-migration.sql`; bu dosya bir
  davranış veya gerçek migration başarısı değildir. Son kaynaklardan yeniden üret.
- Önceki 9. adım yedeği onun belgesinde kayıtlıdır; step 10 öncesi yeni yedek yerine
  geçmez. DB hedefi `localhost\SQLEXPRESS` / `Ayarla`, Windows auth.

## Kontrollerin gerçek durumu

- Son solution Release build: 0 uyarı/0 hata; fakat sonraki moderasyon sayfalaması
  ve suspension helper/spec değişiklikleri **bu son build'den sonra** eklendi.
  Final çalışma ağacının derlendiği iddia edilmez.
- TypeScript ilk sayfa arayüzlerinde başarılıydı. İlk lint import sıralama hataları
  bulundu; ilgili dosyalarda ESLint `--fix` çalıştı. Sonradan trust-center/client
  testleri değişti; final tip/lint tekrar edilmeli.
- EF model migration üretimi başarılı. Üretilen migration'a TVF SQL'i sonradan
  eklendi. Son model/migration uyumu ve gerçek SQL DDL kabulü ayrıca kontrol edilmeli.
- Cursor codec/lookahead, v1 alias/recovery ve client page/scope spesifikasyonları
  eklendi; mevcut dashboard/erişilebilirlik mock'ları sayfa sözleşmesine uyarlandı.
- **Hiçbir yerel test çalıştırılmadı.** Yeni SQL cursor/DST entegrasyon senaryoları
  henüz yazılmadı. Test DB, gerçek e-posta, HTTP/UI/cihaz/yük trafiği yaratılmadı.

## Devam sırası

1. Git durumunu/branch'i, bu notu, yol haritasını, limitleri ve repository
   talimatlarını oku. Kullanıcı değişikliklerini koru. Başlangıç limit okuması
   %53 kullanılmış/%47 kalandı; güncel limit değildir.
2. Cursor ve v1 kaynak incelemesini tamamla. Moderasyon listesi kişi başına bounded
   target resolution yapıyor; indeks ve batch ihtiyacını değerlendir. v1 header'ının
   bilinmeyen sürümlerde yanıltıcı olmamasını ve future v2'nin auto-alias almamasını
   incele. Kurtarma erişimini controller/policy metadata ile tutarlı tut.
3. SQL TVF/model/sorgu taslağını incele: EF translation, IANA/Windows/SQL timezone
   eşlemesi, normal/gece/24saat/kapalı/özel tatil, DST gap/overlap ve merged-window
   sınırları. Çalıştırılmadan SQL entegrasyon regresyon spesifikasyonlarını ekle.
   Eski kullanılmayan in-memory candidate sıralayıcısını gerekirse temizle.
4. API versioning/mobile uyumluluk **politika belgesini** tamamla: eski route'ların
   deprecation/removal şartları, additive DTO/enum alanları, desteklenen v1 ve
   unsupported version davranışı. Otomatik client zorunlu güncellemesi uydurma.
5. Ürün analytics olay sözleşmesi/gizlilik sınırları **henüz yapılmadı**. PII,
   e-posta, message/body, koordinat, arama metni, token ve kullanıcı/tenant kimliği
   taşımayan sınırlı katalog; varsayılan kapalı ve harici collector yok yaklaşımı.
6. Çoklu instance/bağlantı/yük kabul planını **henüz yazmadık**. In-memory realtime
   session registry, SignalR backplane, Data Protection keys ve process-local
   rate-limit sınırlarını belgeleyip tek-instance eğitim sınırını açık bırak.
   Bu testleri kullanıcı yasağı nedeniyle çalıştırma. Ödeme/depozito/abonelik
   eğitim kapsamı kararıyla uygulanmaz; bunu açık ürün kararı olarak kaydet.
7. Yalnız izinli statik kontroller: Release solution build, TS, ESLint, üç platform
   Expo offline export, EF pending-model kontrolü, migration SQL/source incelemesi.
   `dotnet test`, Jest, verify ve uygulama davranış testi yok.
8. Migration kaynakları hazır olunca gerçek DB için COPY_ONLY/CHECKSUM yedeği,
   kullanıcı/işletme sayıları önce/sonra, additive migration ve metadata kontrolü.
   Sırlar/kişisel satırlar çıktı alma; test fixture'lerini gerçek DB'de çalıştırma.
9. Doküman/roadmap'te geliştirme ile ertelenen kabulü ayır; İngilizce commit'ler,
   feature push ve **yalnız geliştirme paketi bitince** normal main merge/push,
   uzak SHA/temiz ağacı doğrulama. Sunucular kapalı kalsın; sonraki iş için dur.

## Komut notları

- PowerShell `login:false`; solution `Ayarla.slnx`.
- Node `C:\Program Files\nodejs\node.exe`; client workdir `apps/ayarla-client`.
- Tip: `node node_modules/typescript/bin/tsc --noEmit`.
- Lint: `node node_modules/eslint/bin/eslint.js src --max-warnings 0`.
- Build: `dotnet build Ayarla.slnx --configuration Release --no-restore`.
- EF: `--project Ayarla.Infrastructure --startup-project Ayarla.WebAPI --configuration Release`.
- `AppDbContextFactory` EF tasarım zamanında API/SMTP başlatmaz.
- SQLCMD mevcut; bağlantı Windows auth, hedefi doğrula. Git write/build cache/
  SQL/network sandbox escalation gerektirebilir. Yetkisiz doğrudan bypass yapma.
