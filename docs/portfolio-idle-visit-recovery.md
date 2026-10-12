# Demo doluluk düzeltmesi — kısa hareketsizlik süresi

## Durum — 2026-10-12

Kullanıcı “8 ziyaret” uyarısını gördü; yalnız teşhisten sonra düzeltmeyi onayladı.
Canlı SQL sayımı **8 aktif lease / 0 hazır / 0 expired** idi. Bu sayı çevrimiçi
kişileri değil, henüz süresi dolmamış ziyaret alanlarını gösteriyordu. Sekme
kapatma eski iki saatlik lease'i bitirmediğinden aynı kişinin farklı cihaz ve
sekmeleri kapasiteyi doldurabiliyordu. Ayrıca istemci tanınmayan 503 yanıtlarını
da yanlış biçimde kapasite doluluğu olarak gösteriyordu.

Kullanıcı bu sekiz ziyaretin tamamının kendi cihazlarına ait olduğunu açıkça
belirtip kapatılmasını istedi. Yalnız snapshot'taki **sekiz exact ziyaret GUID'si**
sona erdirildi. Sonradan aynı yuvayı almış başka kimlik varsa araç durur.
Bu eski ziyaretlerin geçici değişiklikleri arka plan temizliğinde kaldırıldı;
başlangıç verileri değiştirilmedi. Yeni API hazır olduğunda sayım
**8 hazır / 0 aktif / 0 expired** olarak doğrulandı.

Sabit adres:
[Ayarla portföy demosu](https://ayarla-portfolio-demo-salihs-projects-9f34cfc7.vercel.app/).

## Yeni ziyaret kuralı

- Her yeni ziyaret **10 dakikalık** etkin erişim süresi alır. SQL'de ayrıca
  değiştirilmeyen **2 saatlik mutlak üst sınır** (`HardExpiresAtUtc`) vardır.
- Görünür web sayfası veya foreground native uygulama 60 saniyede bir
  `/api/demo/visits/current/heartbeat` üzerinden capability ile süreyi yeniler.
  Yenileme `min(mutlak bitiş, sunucu zamanı + 10 dakika)` ile sınırlıdır.
- Arka plan/gizli sekme ve kapalı uygulama yaşam sinyali göndermediğinden
  son başarılı sinyalden yaklaşık 10 dakika sonra erişim sona erer.
  Birden çok **görünür** cihaz hâlâ ayrı ziyaret sayılır; kişi/IP sayımı yapılmaz.
- Süresi dolmuş veya açıkça bitirilmiş ziyaret yenilenemez. Eski capability,
  JWT ziyaret bağı ve SQL session context kuralları/RLS korunur. Worker veya
  SignalR'ın salt-okunur katalog sorguları ziyaret süresini uzatmaz.
- Sekme kapanışına DELETE/sendBeacon bağlanmadı: normal refresh, kısa uygulama
  geçişi veya tarayıcı geri yüklemesinde geçici veri kaybı yaratılmamalı.
  “Yeni ziyaret” önceki alanı bitirip temiz başlangıç almanın açık yoludur.
- İstemci tek heartbeat'i 15 saniye ile sınırlar; yeniden render, reset veya
  capability değişiminde eski istek iptal edilir. Geç gelen eski yanıt yeni
  ziyaretin durumunu değiştiremez. Transient hata/429/rollout sırasında 404
  yeni bir alan açmaz; mevcut bitiş süresi korunur.
- Geçiş anında var olan yeni ziyaretler silinmeden, eski mutlak sınırları
  korunarak en fazla 15 dakika yeni frontend'e uyum süresi aldı. Eski açık
  önyüzün yenilenmesi gerekir. Onayla kapatılmış sekiz eski ziyaret bu grace
  ile yeniden açılmadı.

Havuzun sekiz yuva ve arka plan temizleme/yeniden hazırlama davranışı korunur.
Hareketsiz alanın erişimi kesilmesi ile 43 tablosunun yeniden hazır olması
aynı an değildir; SQL Basic üzerinde hazırlama kısa bir ek bekleme yaratabilir.
Gerçekten sekiz canlı lease varsa kapasite yanıtı beklenen bir sınırdır.

## Doğru hata ayrımı

| Yanıt | Ekrandaki anlam |
| --- | --- |
| `503 demo-capacity` | Sekiz ziyaret alanı dolu |
| `503 demo-pool-preparing` | Arka planda hazır alan yenileniyor |
| Tanınmayan `503` | Sunucu geçici kullanılamıyor; doluluk iddiası yok |
| Diğer `5xx` | Sunucu hatası |
| `429` | İstek sınırı |
| `409 demo-visit-required` | Önceki ziyaret sona ermiş; açık yeni ziyaret gerekir |

Yalnız açık `demo-pool-preparing` için mevcut beş bounded tekrar korunur.
Belirsiz ağ hatası/doluluk veya kullanıcı veri yazması otomatik tekrarlanmaz.
Kullanıcıya banner'da arka planda/kapalı uygulamanın 10 dakika sonra biteceği
bildirilir; gerçek e-posta/push kapalı demo davranışı değişmez.

## Yayın ve veri koruması

- Branch `codex/demo-idle-lease-recovery`; kod `1d9dd18`, image için ara main
  merge `461821e0e3ac7320579f3cf79161678b10c95aac`.
- [Manuel API-only Linux build](https://github.com/SalihSEMET/Ayarla/actions/runs/38220105942)
  başarılı; image
  `ghcr.io/salihsemet/ayarla-api@sha256:54f4fd0f611db36a5e9214e5f627203e51bf8b250ce9e0c73ff059e707c35175`.
  Repo/DB/export/sırlar yayımlanmadı; image'ın var olan public durumu korunur.
- API revision `ayarla-api-20261011--idle-v7`, **min 1 / max 1**, aynı Consumption
  0,5 CPU / 1 GiB ve Single mode. Eski `--pool-v6` SQL upgrade öncesi inactive /
  0 replica doğrulandı; ARM kapanış kaydı gecikince guard SQL yazmadan durdu.
  Yeni revision sonrası eski kayıt GC'si beklenip tekrar **0** doğrulandı.
  Kesintisiz rollout iddiası yok; kısa bakım kesintisi uygulandı.
- Vercel `dpl_FHczWsb6U1ePDNzVkCKeHmCa6TwH`, production **READY**. Deploy sonucu
  kısa default alias da gösterse de kullanıcının **uzun sabit alias'ı** inspect
  ile aynı yeni build'e bağlı doğrulandı. Paylaşılan URL/CORS origin değişmedi.
- Secret referansları, JWT/QR/PFX/key ring, mount/probes, trusted proxies,
  network/SQL SKU ve spending limit değişmedi. Vercel env/protection ve Git
  otomatik deployment ayarı değiştirilmedi.
- SQL yalnız **AyarlaPortfolio**: Visits'e mutlak bitiş sütunu, kontrollü yenileme
  prosedürü ve yeni lease oluşturma süresi eklendi. `MaintainPool` ve v5 slot
  kopyalama/temizlik template'leri yeniden kurulmadı. Taze SQL üreticisi v7'yi içerir.
- Yerel SQL bağlantısı/DDL/DML, migration/drop/import/seed yok. Yerel API 5165 ve
  frontend 8081 kapalı kaldı. Başlangıç `dbo`/`ops`/görseller aynı.
- Kullanıcı geçici tek-IP erişimini ayrıca onayladı. İlk güvenli araç bağlantıyı
  zaten izinli gördüğünden kural açmadan durdu. Sonraki girişimde SQL 40615 ile
  exact IPv4 doğrulandı ve onaylı `portfolio-performance-administrator` kuralı
  oluşturuldu; **PUT sonrası doğrulama GET'i DNS hatası verdi**. Daha sonra
  private access kanıtı + ARM sayımı, oluşan tek kuralı doğruladı. İlk “yeni kural
  oluşmadı” değerlendirmesi kullanıcıya açıkça düzeltildi. Geniş IP/All Azure/NAT
  erişimi eklenmedi; var olan 161 exact DB-level API kuralı ve sıfır DB range
  kuralı doğrulandı. Kabul sonunda exact geçici kural kaldırıldı; server firewall
  tekrar **0**, DB egress değişikliği **0** ve API readiness **200** doğrulandı.

## Dar kabul ve devam

Genel suite çalıştırılmadı. Backend ve SQL generator build 0 warning/error;
istemci typecheck ve değişen dosyaların lint'i, PowerShell syntax ve üretilen
SQL'in **263** dış/iç fragment syntax kontrolü geçti. SQL generator DB bağlantısı
açmaz. Yedi izinli hata sınıflandırma assertion'ı gerçek istemci yardımcı
fonksiyonunu transpile ederek geçti; app/server/SQL/network veya Jest suite yok.

Gerçek tarayıcıda yeni ziyaret açıldı; banner yeni 10 dakika kuralını gösterdi,
Keşfet 8 işletme ve sekiz logo gösterdi; warn/error console listesi boş.
Geçici kontrol sekmesi kapatıldı; normal hareketsizlik kuralıyla geri dönüştürülür.
Görsel kanıt `discovery-idle-proof.jpg` özel evidence klasöründe.

İzinli bulut kabulü **12 kontrolle geçti**. **887 saniyelik gerçek gözlemde** A,
17 başarılı yaşam sinyali alırken B hiç almadı. B'nin normal idle bitişi sonrası
GET/heartbeat 409; A hâlâ aktif ve 8 başlangıç işletmesini görüyor. Mutlak
bitiş allocation evidence'ının UTC zamanı + iki saat ile eşleşti ve heartbeat
ile uzamadı. Yalnız A'nın mutlak süresi köşe kontrolü için beş saniyeye
kısaltıldı; heartbeat bu sınırı aşmadı, bitince 409 verdi. Bu hızlandırılmış
köşe kontrolü gerçek iki saat beklenmiş gibi sunulmaz. 55 başlangıç tablosunun
tam hash'leri aynı. İki kendi kabul capability'miz sonunda 409 ile reddedildi;
kabulde başka ziyaret değiştirilmedi. Nihai kayıt
`lifecycle-acceptance-resumed.private.json`.

İlk kontrol aracı `ConvertFrom-Json`'un UTC DateTime değerini tekrar string
olarak parse ettiğinden yerel kültürde **12 Ekim → 10 Aralık** hatası yaptı.
Uygulamanın JS/SQL süre hesabında bu hata yoktur. Kendi bekleyen kontrol
komutu durduruldu; 887 saniye / 17 heartbeat progress kanıtı ve aynı iki
private kabul capability'si korunarak devam edildi, yeni alan tahsis edilmedi.
UTC DateTime artık türünü kaybetmeden DateTimeOffset'a çevrilir; string ise
invariant UTC parse kullanılır. Normal gözlem döngüsü ayrıca 15 dakika ile
sınırlıdır. İlk aşamadaki dört başlangıç kontrolü console'da geçmişti; 12
nihai kontrol bu korunmuş gözlem, mevcut iki ziyaret ve bitiş sınırları içindir.

Tarayıcı kontrolünün kapanmış alanı da normal idle süresiyle temizlendi.
**Son kapanış sayımı: 8 hazır / 0 aktif / 0 expired**. Sonradan kullanıcı yeni
ziyaret açarsa bu sayım doğal olarak değişir; yeni ziyaretleri topluca kapatma
yetkisi çıkarılmaz. Bu sekiz alanın sayılması sekiz gerçek çevrimiçi kişi
olduğu anlamına gelmez.

Özel kanıtlar Git-ignored/ACL-korumalı
`artifacts/portfolio-performance/20261012-idle-v7` altında. Yönetici sırları,
capability/JWT, ziyaret GUID listesi, private snapshot ve BACPAC commit edilmez.
`upgrade-portfolio-lifecycle.ps1` snapshot/sekiz sahipli ziyaret/upgrade aşamalarını
ayırır; aynı işlem körlemesine tekrarlanmaz. `verify-portfolio-lifecycle.ps1`
yalnız kendi kabul ziyaretlerini değiştirir/kapatır.

Yaklaşık bir aylık gösterim, manuel kredi takibi ve otomatik kapanma olmadığı
kuralı değişmedi; maliyet/sınırlar [performans kaydındadır](portfolio-startup-performance.md).
Bu adım kapanınca kabul/işletim notları normal main merge/push ile tamamlanır;
sonraki iş için kullanıcı talimatı beklenir.

Yayın/CLI yönergeleri exact proje ve gerçek alias mapping'ini doğrulamayı;
doğrulama yönergesi yalnız izinli yaşam döngüsü sınırlarını gözlemlemeyi
yönlendirdi. Mevcut Azure/.NET mimarisi değiştirilmedi. Görünürlük davranışı
[Page Visibility](https://developer.mozilla.org/en-US/docs/Web/API/Page_Visibility_API)
ve [React Native AppState](https://reactnative.dev/docs/appstate) ile izlenir;
istemci düzenlemesinden önce repo talimatıyla exact Expo SDK 57 belgesi okundu.
