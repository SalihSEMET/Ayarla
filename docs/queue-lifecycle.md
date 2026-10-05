# Canlı sıra yaşam döngüsü

Bu belge yol haritasındaki **3 — Canlı sıra yaşam döngüsü** paketinin API,
zaman, kapasite ve veritabanı kurallarını açıklar. Randevu yaşam döngüsüyle
aynı durum modeli kullanılmaz; canlı sıranın kendi durumları ve zaman sınırları
vardır.

## Katılım penceresi

Availability ve Join aynı `QueueWindowResolver` üzerinden hesaplanır. Açık bir
kuyruk penceresi aşağıdaki aralıkların kesişimidir:

- İşletmenin saat dilimindeki çalışma saatleri.
- Çalışanın o yerel tarihteki aktif, tarihli çalışma programı.
- Günlük politikanın yerel gün aralığı veya bölünmüş politikanın sabah/öğleden
  sonra aralığı.

Hesaplama işletmenin saat diliminde yapılır; sonuçlar ve kaydedilen zamanlar
UTC'dir. Aralıklar `[başlangıç, bitiş)` biçimindedir: tam bitiş anında yeni
katılım veya hizmet başlangıcı yapılamaz. Gece yarısını aşan işletme saatleri
desteklenir; kuyruk politikası yine yerel güne bağlıdır. Birbirine bitişik çalışan
programları tek kesintisiz aralık oluşturur, gerçek program boşluğu pencereyi
kapatır. Bölünmüş politikada sabah kaydı öğleden sonra kotasına otomatik
taşınmaz.

Katılım sırasında `WindowEndsAtUtc` kayda yazılır. Daha sonra programı veya
çalışma saatini uzatmak mevcut kaydın son tarihini uzatmaz. Kapatılan veya
kısaltılan çalışma aralığı, pasifleştirilen işletme/çalışan/hizmet ya da devre dışı
bırakılan politika için bekleyen/çağrılan kayıtlar uzlaştırma sırasında kapanır.
Hizmete başlanmış `Serving` kayıtları korunur.

`GET /api/queue/availability` şu alanları döndürür:

- `isEnabled`: hizmet için etkin ve onaylı bir kuyruk politikasının bulunması.
- `canJoin`: pencerenin açık ve kotanın müsait olması.
- `unavailableReason`: `queue-disabled`, `business-closed`,
  `employee-unavailable` veya `queue-full`; katılım mümkünse `null`.
- `windowStartsAtUtc`, `windowEndsAtUtc`: mevcut açık kesişim; açık pencere
  bulunmazsa `null`.
- `localDate`, `period`, kapasite sayaçları ve tahmini bekleme süresi.

`isEnabled` tek başına sıraya girilebileceğini ifade etmez; istemci `canJoin`
alanını kullanır. Sunucu katılım koşullarını transaction içindeki kilitlerden
sonra yeniden kontrol eder.

## Kota ve sıra sırası

Kota aynı tenant, hizmet, yerel tarih ve dönem içindeki aktif `Waiting`,
`Called`, `Serving` ve `Completed` kayıtlarını sayar. `Cancelled`, `Expired`
ve `NoShow` kotayı tüketmez; gelmeyen müşterinin kotası yeniden kullanılabilir.

`QueueNumber` günlük hizmet kuyruğunun bilet numarasıdır ve yeniden kullanılmaz.
Sıraya geri koyulan müşterinin bilet numarası korunur, konumu kuyruğun sonuna
taşınır. Çağırma sırası `WaitingSinceUtc`, ardından `QueueNumber` ile belirlenir.
Katılım ve geri koyma aynı kilit altında artan bir konum zamanı ayırır; aynı
sunucu zamanında gelen yeni müşteri geri koyulan müşterinin önüne geçemez.

Bir çalışanın bütün hizmetleri, günleri ve dönemleri birlikte değerlendirilir:
aktif kayıtlar arasında aynı anda en fazla **bir `Called` veya `Serving`**
bulunabilir. Önceki günden devam eden hizmet de yeni çağrıyı engeller. Bu kural
hem transaction/kilit protokolüyle hem SQL Server filtered unique index'iyle
korunur. Join kilit sırası `customer → business → employee`; diğer kuyruk
mutasyonları `business → employee` sırasını kullanır.

## Durumlar ve uçlar

Personel uçları owner/employee policy'si, güvenilir tenant bağlamı ve güncel
işletme sahipliği veya aktif çalışan profiliyle doğrulanır. Çalışan yalnız kendi
kayıtlarını yönetebilir. Müşteri yalnız kendi bekleyen kaydını iptal edebilir.

| İşlem | HTTP ve route | İzin verilen durum / sonuç |
| --- | --- | --- |
| Sıraya katıl | `POST /api/queue/entries` | Açık pencere ve müsait kota → `Waiting` |
| Müşteri iptali | `PUT /api/queue/entries/{id}/cancel` | Kendi `Waiting` kaydı → `Cancelled` |
| Sıradakini çağır | `POST /api/queue/staff/services/{serviceId}/call-next` | Çalışanda blocker yoksa sıradaki `Waiting` → `Called` |
| Tekrar çağır | `PUT /api/queue/staff/entries/{id}/recall` | Yalnız `Called`; çağrı zamanı ve son tarihi yenilenir |
| Atla / gelmedi | `PUT /api/queue/staff/entries/{id}/no-show` | Yalnız `Called` → `NoShow` |
| Sıranın sonuna koy | `PUT /api/queue/staff/entries/{id}/return-to-queue` | Yalnız `Called` → `Waiting`; çağrı alanları temizlenir |
| Hizmete başla | `PUT /api/queue/staff/entries/{id}/start` | Süresi dolmamış `Called` → `Serving` |
| Hizmeti tamamla | `PUT /api/queue/staff/entries/{id}/complete` | `Serving` → `Completed`; kapanıştan sonra da mümkündür |

Personel DTO'sundaki `canStart`, `canComplete`, `canRecall`, `canMarkNoShow` ve
`canReturnToQueue` alanları mevcut durumu ve zaman sınırlarını yansıtır.
`WaitingSinceUtc`, `WindowEndsAtUtc`, `CalledExpiresAtUtc`, `ExpiredAtUtc` ve
`NoShowAtUtc` istemciye taşınır. Varsayılan personel operasyon listesi, bugünkü
kayıtlara ek olarak önceki tarihten devam eden `Serving` kayıtlarını da gösterir;
açıkça tarih seçilirse o tarih filtresi uygulanır.

Geçersiz/gecikmiş durum geçişi `409 Conflict` döner. İstemci bu durumda ilgili
kuyruk/availability sorgusunu yeniler ve güncel aksiyonları gösterir; eski ekran
durumuna dayanarak işlemi otomatik tekrar etmez. Yetki ihlalleri `403`, bulunmayan
kayıtlar `404` döner. Kilit altında yapılan expiry, sonrasındaki katılım veya
aksiyon `409` ile reddedilse bile kaydedilir.

## Timeout ve otomatik kapanış

`QueueLifecycle:CalledTimeoutMinutes` varsayılan **5 dakika**, desteklenen aralık
**1–120 dakika**dır. Çağrı son tarihi pencere bitişini aşamaz. Tekrar çağırmak
çağrı süresini yeniden başlatır; işletme/politika penceresini uzatmaz. Personel
çağrılmış bir müşteriyi timeout beklemeden elle `NoShow` yapabilir.

Hangfire `queue-lifecycle-reconciliation` işini UTC takvimle her dakika
çalıştırır. `QueueLifecycle:BatchSize` varsayılan `100`, desteklenen aralık
`1–1000`dir. Worker bütün ilgili çalışan gruplarını ziyaret eder; her grubu ortak
kilitler altında tekrar okur. Availability, müşteri/personel okumaları ve
aksiyonlar da gecikmiş kayıtları işlem öncesinde uzlaştırır.

- Pencere bitmişse `Waiting` ve `Called` → `Expired`.
- Pencere hâlâ açıksa, çağrı süresi dolmuş `Called` → `NoShow`.
- Her iki sınır aşılmışsa pencere kapanışı önceliklidir: sonuç `Expired` olur.
- `Serving` otomatik kapanmaz; yetkili personel hizmeti tamamlayabilir.

Bu nedenle arka plan işi birkaç saniye gecikse bile eski bir çağrı yeni
operasyonu kalıcı olarak kilitlemez.

## Bekleme tahmini ve bildirim sınırı

Bekleme tahmini, çalışan genelindeki devam eden hizmetin
`hizmet süresi + buffer − geçen süre` değerini sıfırın altına düşürmeden alır.
Çağrılmış müşterinin tam hizmet/buffer süresini ve hedefin önündeki bekleyen
müşterilerin sürelerini ekler; sonuç yukarı yuvarlanmış dakikadır. Başka hizmette
devam eden işlem de beklemeyi etkiler. Tahmin planlanan sürelerden türetilir;
hizmetin gerçek bitişi veya çağrılmış müşterinin geliş zamanı için garanti değildir.

Çağırma/tekrar çağırma sonrasında push best-effort gönderilir. Push sağlayıcısı
başarısız olduğunda hata loglanır; kaydedilmiş kuyruk işlemi başarılı kalır.
Kalıcı genel notification inbox, transactional outbox, teslim retry/receipt ve
kanallar arası deduplication yol haritasındaki **4 — Bildirim güvenilirliği**
paketine aittir. Bu pakette kuyruk çağrısının push teslim garantisi bulunmaz.

## Windows SQL Server ve migration

Yerel hedef veritabanı `Ayarla`, instance `localhost\SQLEXPRESS`tir. `master`
bağlantısı yönetim/test bağlantısı içindir; uygulama connection string'inin
veritabanı `Ayarla` olmalıdır. Windows integrated authentication ve yerel
geliştirme sertifikasıyla PowerShell örneği:

```powershell
dotnet user-secrets set --project Ayarla.WebAPI "ConnectionStrings:DefaultConnection" "Server=localhost\SQLEXPRESS;Database=Ayarla;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False;"
dotnet ef database update --project Ayarla.Infrastructure --startup-project Ayarla.WebAPI -- --environment Development
```

JWT ve QR signing key'leri de README'deki local secret yapılandırmasına göre
verilmelidir. Gerçek anahtarlar tracked settings dosyalarına yazılmaz.
`TrustServerCertificate=True` burada yerel geliştirme bağlantısı içindir.

`20261005183550_CompleteQueueLifecycleIntegrity` migration'ı:

- Bekleme konumu, çağrı son tarihi, pencere bitişi ve terminal durum zamanlarını
  ekler; `NoShow = 7` enum değerini açar.
- Legacy `WaitingSinceUtc` değerini `JoinedAtUtc` ile, eski çağrı son tarihini
  `CalledAtUtc + 5 dakika` ile doldurur. Eski `Expired` kayıtlarına güvenli bir
  terminal zaman yazar.
- Legacy `WindowEndsAtUtc` değerini nullable bırakır. Reconciler ilk okumada
  mevcut programdan uygun pencereyi çözer; eski/güvensiz kayıtları expire eder.
- Aynı çalışanda birden fazla aktif `Called/Serving` varsa yükseltmeye başlamadan
  SQL hata **51021** ile durur; çelişen kayıtlar bilinçli olarak çözülmelidir.
- `NoShow` kaydı varsa rollback SQL hata **51022** ile durur. Bu kayıtların
  anlamı korunmadan eski modele sessiz dönüş yapılmaz.

2026-10-05 doğrulamasında migration yerel `Ayarla` veritabanına uygulandı.

## Paket doğrulaması

2026-10-05 paket kapanışındaki backend sonuçları:

- Release solution build: **0 hata, 0 uyarı**.
- Domain: **172/172**.
- Architecture: **64/64**.
- Infrastructure, gerçek SQL Server: **92/92**, **0 skipped**.
- Infrastructure kapsamı **12 queue fact** ve **5 yeni queue migration testi**
  içerir; kapalı saatler, program/politika sınırları, timeout, eski kayıtlar,
  eşzamanlı çağrı, çalışan genelindeki blocker, requeue sırası, hizmet bekleme
  tahmini, randevu ile eşzamanlı sıra katılımı ve migration güvenlik kapıları
  doğrulanmıştır.

SQL Server testleri benzersiz geçici veritabanları oluşturup kendi verilerini
temizler. PowerShell'de test bağlantısı örneği:

```powershell
$env:AYARLA_TEST_SQLSERVER = "Server=localhost\SQLEXPRESS;Database=master;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False;"
dotnet test tests/Ayarla.Infrastructure.Tests/Ayarla.Infrastructure.Tests.csproj --configuration Release --no-build --no-restore
```

Connection değişkeni tanımlı değilse SQL Server testleri atlanır; gerçek SQL
doğrulaması için değişken tanımlanmalıdır. İstemci doğrulamasının nihai sonuçları
ana adımın resume/kapanış kaydında tutulur.
