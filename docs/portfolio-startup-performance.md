# Portföy demosu — hazır alan havuzu ve sürekli açık API

## Durum — 2026-10-12

**Daha yeni ziyaret yaşam döngüsü:** [Doluluk/hareketsizlik düzeltmesi](portfolio-idle-visit-recovery.md)
10 dakikalık yenilenebilir idle süreyi ve değişmeyen 2 saatlik mutlak üst sınırı
getirir. Aşağıdaki ilk yayının salt iki saatlik lease açıklaması tarihçedir.

Kullanıcı, yaklaşık bir aylık portföy gösterimi için API'nin sürekli açık
kalmasını ve ziyaret alanlarının önceden hazırlanmasını onayladı. Bu kayıt,
önceki yayın belgelerindeki **min 0 / istek içinde kopyalama** durumunu günceller.
Genel uygulama testi onayı değildir; yalnız bu değişikliğin bulut kabulü ayrıca
onaylandı. Yerel API/frontend kapalı, yerel SQL'e bağlantı yok.

Sabit adres:
[Ayarla portföy demosu](https://ayarla-portfolio-demo-salihs-projects-9f34cfc7.vercel.app).

## Uygulanan değişiklikler

- Aynı Azure Container Apps Consumption API, **min 1 / max 1**, 0,5 CPU / 1 GiB,
  Single revision mode. Eski `--0000002` inactive ve sıfır replica olmadan yeni
  `--pool-v6` açılmadı. Yeni revision hazır ve bir replica çalışıyor.
- API image: `ghcr.io/salihsemet/ayarla-api@sha256:e84a50392667e25f761f08b29ba257da6babcba12b54f31b4bb89103475be47a`.
  Kaynak main `f3eca5393cb75a2c86d39b543f77a77c9d0e3672`;
  [manuel Linux image build](https://github.com/SalihSEMET/Ayarla/actions/runs/38214856312)
  başarılı. Image yalnız API kodu içerir; veritabanı, hesap export'u ve sırlar yok.
- Vercel production build `dpl_6XXERdYs2sjXz324cxCbMiAfDU7y` READY; sabit alias
  bu build'e bağlı. CLI 63.1.2 ile `--prod --skip-domain` kullanıldı, fakat
  sonuçta sabit alias yine atandı. Dağıtım sonrasında inspect ile doğrulandı;
  kabulden sonra ayrı bir promote yapılmış gibi değerlendirilmemeli.
- Vercel/env/security, API secret referansları, key ring, mount/probes, trusted
  proxy, exact CORS origin ve SQL Basic SKU değişmedi. Yeni ücretli hizmet,
  dedicated node, NAT, Log Analytics, cron/ping veya otomatik kapatma eklenmedi.

`demo.PoolSlots` sekiz sabit alanın hazır durumunu SQL'de saklar.
`demo.CreateVisit` yalnız kısa transaction ile hazır alanı sahiplenir ve yeni
GUID/anahtar/iki saat lease verir. HTTP isteğinde 43 tablo kopyalama veya eski
alan temizliği artık yoktur. Havuz worker'ı en az iki hazır alan rezervi hedefler;
aktif + hazır alan toplamı sekiz sabit yuvayla sınırlıdır.

`demo.MaintainPool` tek seferde bir **aktif olmayan** alanı arka planda temizleyip
başlangıç verisinden yeniden hazırlar. Hazır alan sahiplenme kilidi ağır
kopyalama boyunca tutulmaz. Ayrı session kilidi iki bakım sürecini serileştirir;
worker fiziksel, pooling kapalı SQL bağlantısı kullanır. İptal/hata halinde
transaction geri alınır; yarım alan Ready olarak yayımlanmaz. Havuz durumu
restart'tan sonra da SQL'de kalır. Yeni haftada eski tarihli hazır alanlar tekrar
hazırlanır; aynı haftanın demo tarih kaydırma kuralı korunur.

Aktif ziyaret kopyaları değiştirilmez. Kurulumdaki üç aktif lease korundu.
Süresi dolmuş veya kullanıcının bitirdiği alanın temizlenmesi açılış isteğinden
ayrıdır. Yeni GUID sayesinde eski SQL session context / capability yeniden
kullanılan alana erişemez; RLS ve ziyaret bağlamı kontrolleri kaldırılmadı.

Havuz yenileniyorsa `503 demo-pool-preparing` + `Retry-After: 15` döner.
İstemci yalnız bu açık **alan verilmemiş** yanıt için beş kez bekleyerek tekrar
kontrol eder. Dolu havuz, 429, ağ timeout'u veya belirsiz hata otomatik tekrar
edilmez. Her açılış fetch'i 15 saniye ile sınırlı; süresiz spinner yerine
ilerleme/hata ve kullanıcı kontrollü yeniden deneme vardır.

## Koruma ve kabul

- `AyarlaPortfolio` dışında bağlantı yok; yerel DB, migration/drop/seed/import yok.
- Import edilmiş `dbo`/`ops` verileri ve ortak başlangıç görselleri değiştirilmedi.
  Kurulum öncesi/sonrası 55 başlangıç tablosunun tam bulut hash'leri aynı.
- Yalnız mevcut `demo` kontrol şeması güncellendi. Yeni EF migration yok;
  mevcut v5 CreateSql/CleanupSql template'leri korunur. Yeni temiz kurulum SQL
  üreticisi havuz kontrol düzlemini de içerir (v6); canlıya yeniden import yapılmadı.
- API ve generator build, client typecheck, değişen dosyaların lint'i, PowerShell
  syntax ve üretilen SQL'in 262 dış/iç fragment parse kontrolü geçti.
  Bunlar davranış kabulüyle karıştırılmaz; genel suite çalıştırılmadı.
- İzinli bulut kabulünde **23 kontrol geçti**: bakım devam ederken hazır alan
  sahiplenme, iki ziyaretin profil değişikliklerinin ayrımı, başka ziyaret JWT'sinin
  reddi, kapatılan alanın yeniden hazırlanması, aynı yuvada yeni GUID ile
  başlangıç profilinin geri gelmesi, eski capability/SQL context reddi ve
  55 baseline tablo hash'inin değişmemesi. Sonuç `acceptance-confirmed.private.json`.
- Üç HTTP ziyaret oluşturma ölçümü **524, 494 ve 296 ms**. Bunlar yalnız bu
  ölçümlerdeki hazır havuz allocation süreleridir; tüm sayfanın yüklenme süresi
  veya her bağlantıda garanti edilen süre değildir.
- İlk çalışmada aynı 23 işlevsel kontrol geçti (448, 651, 287 ms); kontrol
  aracının finally temizliği, önceden kapatılmış A ziyaretindeki beklenen
  `409 demo-visit-required` yanıtını yanlış başarısız saydı. İlk kanıt korundu;
  temizlik ayrımı düzeltildi ve yukarıdaki teyit tamamlandı. Üç kabul capability'si
  sonunda kapatıldı/reddedildi (409, 204, 204); başka ziyaret kapatılmadı.
- Gerçek yeni tarayıcı sekmesi sabit origin'de birkaç saniyede başlangıç
  ekranını gösterdi; uzun hazırlık spinner'ı görülmedi. Keşfet **8 işletme**
  gösterdi. Sekiz logo complete / naturalWidth 512, warn/error console listesi
  boş. Tarayıcı kontrol sekmesi kapatıldı; onun normal lease'i en fazla iki
  saat içinde sona erer (sekme kapatma bir sunucu silme sinyali değildir).
- Kapanış sayımı: 3 hazır alan, 4 aktif ziyaret (3 korunmuş + 1 tarayıcı
  kontrolü), 0 temizlenmeyi bekleyen expired alan. İki-ready hedefi bir üst
  sınır değildir: biten alanlar geri dönüştürüldüğünde rezerv daha büyük olabilir.
- Geçici `portfolio-performance-administrator` **tek-IP** server firewall kuralı
  kaldırıldı; kalan server kural sayısı **0**. Onaylı 161 exact DB-level API
  egress kuralı değiştirilmedi. Geçici SQL erişimi açık bırakılmadı.

Özel kanıtlar Git-ignored, ACL-korumalı
`artifacts/portfolio-performance/20261012-pool-v6` altında tutulur.
`api-before.private.json` geri dönüş ayarlarını ve yalnız secret referanslarını
içerir. Token, JWT, SQL parolası, yönetici IP'si, BACPAC veya fixture parolası
bu belgeye/commit'e konulmaz.

Görsel kanıtlar aynı özel klasörde `discovery-proof.jpg` ve
`discovery-businesses-proof.jpg`; repoya ve deployment paketine eklenmez.

## İşletim ve maliyet sınırları

Min 1, API'nin trafik yokken sıfıra ölçeklenmesini engeller; platform bakımı,
restart, SQL yoğunluğu veya ağ sorunu olmamasını garanti etmez.
[Azure ölçekleme açıklaması](https://learn.microsoft.com/en-us/azure/container-apps/scale-app).

Önceki hesap: 30 gün 0,5 CPU / 1 GiB API tamamen idle ise ücretsiz kota dahil
yaklaşık **10 USD**, tamamen aktif ise yaklaşık **33,5 USD**. API için
15–20 USD planlama tahmini kesin fiyat/üst limit değildir. Havuz hazırlığı ve
worker'lar trafik yokken de aktif CPU kullanımına yol açabilir; gerçek fatura
aktif süreye, aylık ücretsiz kotanın diğer uygulamalarda kullanımına, isteklere
ve ağa bağlıdır. SQL Basic yaklaşık 4,83 USD/30 gün ve depolama/ağ ayrıca gelir.
[Consumption faturalaması](https://learn.microsoft.com/en-us/azure/container-apps/billing),
[güncel fiyatlandırma](https://azure.microsoft.com/en-us/pricing/details/container-apps/).

Öğrenci spending limit açık kalır. Bir ay sonra kendiliğinden kapanmaz; kullanıcı
krediyi manuel takip edeceğini belirtti. Yeni shutdown/hatırlatıcı otomasyonu
istenmedi ve oluşturulmadı. Min 0'a dönme veya yayını kapatma ayrı talimat ister.

SQL Basic 5 DTU ve sekiz yuva sınırı değişmedi. Aynı anda çok yeni ziyaret
gelirse rezerv tükenebilir ve arka plan hazırlığı beklenir; kapasite doluysa
beklenen 503 döner. Sınırsız eşzamanlı ziyaret, sabit saniye garantisi veya
kapsamlı yük/iki saat TTL testi iddiası yoktur. Genel uygulama test yasağı sürer.

Devam araçları: `upgrade-portfolio-pool.ps1` exact cloud hedefini ve tek-IP
kurulum erişimini sınırlar; mevcut snapshot/kurulum körlemesine tekrarlanmaz.
`publish-portfolio-performance.ps1` eski revision'ı durdurmadan yeni süreci
açmaz. `verify-portfolio-performance.ps1` yalnız kendi geçici kabul ziyaretlerini
değiştirir/kapatır; gerçek ziyaretlere ve baseline'a yazmaz.

Çalışma branch'i `codex/portfolio-startup-performance`; kod `77d0d65`, image için
ara main merge `f3eca539`. Kabul/işletim notları normal main merge/push ile
tamamlanınca bu paket kapanır; sonraki iş için kullanıcı talimatı beklenir.

Yayın/CLI yönergeleri exact proje/origin kontrolünü ve alias'ın gerçekten
yeni build'e bağlı olduğunun incelenmesini yönlendirdi. Doğrulama yönergesi
genel suite yerine izinli tarayıcı → API → ziyaret verisi → ekran akışını
tamamlamayı yönlendirdi. Mevcut Azure/.NET mimarisi değiştirilmedi.
