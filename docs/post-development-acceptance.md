# Geliştirme sonrası kabul — 2026-10-09

Kullanıcı ana geliştirme tamamlandıktan sonra aşağıdaki üç aşamayı birlikte
onayladı. Bu yeni talimat, bu kabul çalışması için önceki yerel test ertelemesini
kaldırır. Son teslim/portföy düzeni bu çalışmanın dışında ve sonraki talimata bağlıdır.

1. Toplu işlev testleri: kimlik, e-posta challenge/outbox, parola kurtarma,
   tenant/rol izolasyonu, işletme/çalışan/hizmet, takvim/randevu, sıra, QR,
   mesajlar, bildirimler, güven/moderasyon ve marketplace.
2. Önyüz ve performans: istemci veri/oturum/sayfalama, web erişilebilirliği,
   gerçek tarayıcı görünümü ve tek-instance sentetik yük ölçümü.
3. Bulguların kök nedenlerini düzeltme ve ilgili/toplu regresyonları yeniden çalıştırma.

## Çalışma sınırları

- Her aşama ayrı `codex/acceptance-*` branch'i; önemli parçalar İngilizce
  Conventional Commit, aşama sonunda normal main merge/push ve uzak SHA kontrolü.
  Kullanıcı bu üç aşamaya birlikte izin verdi; üçüncü aşama sonunda durulur.
- Gerçek `Ayarla` hesapları silinmez ve test fixture'i olarak kullanılmaz.
  `AYARLA_TEST_SQLSERVER` localhost\\SQLEXPRESS/master'a işaret eder; testler
  kendi GUID son ekli veritabanlarını oluşturur, migrate eder ve yalnız onları temizler.
- `AYARLA_TEST_GMAIL_LIVE=0`: gerçek posta/push gönderimi yok. HTTP e-posta
  yolculukları gerçek controller/SQL/outbox ve sahte transport ile doğrulanır;
  bu sonuç Gmail gelen kutusuna teslim kanıtı değildir.
- Test sunucuları gerekiyorsa geçici, sentetik ve arka plan işleri kapalıdır.
  Çalışma sonunda API/frontend kapalı bırakılır. Yerel Gmail/JWT/QR sırları korunur.
- Fiziksel Android/iOS kamera/GPS/push kabulü ve çoklu instance altyapısı,
  yalnız otomatik test veya web görünümüyle geçmiş sayılmaz.

## Başlangıç

- Main: `e39d7ed`; aşama 1: `codex/acceptance-01-functional`.
- API/frontend kapatıldı, 5165/8081 dinleyicisi yok.
- .NET Release ve istemci bağımlılıkları mevcut; Expo SDK 57 sürümlü dokümanı okundu.
- Başlangıç limiti %64 kullanılmış / %36 kalan; bu iş maliyeti garantisi değildir.

## Aşama 1 — sonuçlar

İlk ölçüm tamamlandı. Ham TRX/Jest çıktıları Git dışında `artifacts/acceptance*` altında.
İlk istemci denemesi sandbox transform-cache `EPERM` nedeniyle testleri hiç
çalıştıramadı; bu uygulama hatası olarak sayılmadı. Normal Windows ortamında,
proje içi önbellekle tekrarlandı. Başarısız testler üçüncü aşamada ele alınacak;
bu ilk ölçüm sıfır hata kabulü değildir.

| Paket | Geçen | Başarısız | Durum |
| --- | ---: | ---: | --- |
| Architecture / gerçek HTTP + SQL | 317 | 0 | Tamamlandı |
| Domain | 183 | 0 | Tamamlandı |
| Infrastructure / SQL | 177 | 7 | Düzeltme gerekli |
| İstemci native-preset | 353 | 0 test, 1 suite yükleme hatası | 53/54 suite çalıştı |

Canlı Gmail testi açıkça filtre dışındadır. SQL'e bağlı testler atlanmadan
çalıştı. İstemci sonuç yazdıktan sonra kapanmayan async handle için süreç
durduruldu; normal temiz kapanış başarısı olarak sayılmaz.

### Üçüncü aşamaya aktarılan bulgular

- QA-01: Eşzamanlı randevu/audit senaryosunda beklenen başarı raporlanamadı;
  yarış sonuçları ve fixture birlikte incelenecek (kök neden aşağıda).
- QA-02: Mesai silme fixture'inde işletme/timezone satırı bulunmuyor.
- QA-03: Ops entity sayısı ve reminder unique index beklentileri güncel modele uymuyor.
- QA-04: Üç işletme kayıt senaryosu güncel katalog dışında kategori kullandığından
  kimlik kuralına ulaşmadan doğrulamada reddediliyor.
- QA-05: Native Jest, `expo-router/js-tabs` üzerinden gelen ESM
  `decode-uri-component` paketini transform etmiyor.
- QA-06: Native Jest tamamlandıktan sonra açık async handle kalıyor.

Bu bulgulara göre üretim güvenliği gevşetilmez; yanlış/eskimiş fixture veya
beklenti uygulama kusuru olarak gösterilmez.

## Aşama 2 — sonuçlar

`codex/acceptance-02-ui-performance`: opt-in gerçek Kestrel/SQL/WebSocket
fixture'i eklendi. 1.002 işletme ve 103 randevu yalnız GUID test DB'sinde;
102 randevunun cursor sayfaları eksiksiz/tekrarsız ve açık işletme keşfi
şehir filtresiyle 1.001 sonuç / 20 kayıt sayfası olarak doğrulandı.
Legacy ve v1 API başarılı, desteklenmeyen v2 404. Şehir/konumsuz open-now
400 kuralı korunuyor.

Son ölçüm `artifacts/acceptance/runtime/runtime-final.trx`: 1 test geçti,
0 hata. Her grupta yeni JWT, 1/10/50 QR WebSocket bağlantısı ve yeniden
bağlanma; SignalR heartbeat ile 100 saniye boyunca sınırlı HTTP okuma yükü.

| Eşzamanlı HTTP istemcisi | İstek | p50 | p95 | p99 | HTTP hata |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 366 | 8,3 ms | 14,0 ms | 39,4 ms | 0 |
| 10 | 3.648 | 10,3 ms | 23,5 ms | 41,1 ms | 0 |
| 50 | 18.734 | 11,9 ms | 38,2 ms | 69,2 ms | 0 |

Toplam 22.748 okuma; her grup 100,2 saniye. Working set yaklaşık
276–285 MiB. Bunlar bu bilgisayardaki tek-instance başlangıç ölçümleri;
üretim SLA'sı, 10k/100k veri veya çoklu-instance kabulü değildir.
İlk araç denemelerindeki eksik şehir parametresi, uzayan WebSocket kapanışı
ve süresi dolan test token'ı araçta düzeltildi; ürün kusuru olarak sayılmadı.

Gerçek tarayıcı (computer-use): 1440×900 yönetici özeti ve ikinci randevu
sayfası; 390×844 ekip/hizmet, QR, anonim keşif/filtre ve işletme ayrıntısı
görüntülendi. Ekip ve QR'da scrollWidth=viewport=390, gizli alanda odak yok.
Veri 403/tenant hatası vermeden geldi. Web DOM/navigator testleri 4/4 geçti
(SVG accessible prop, outgoing focus, same-screen focus, push/back).
Kanıtlar Git dışındaki `artifacts/acceptance-desktop.jpg` ve
`artifacts/acceptance-mobile-qr.jpg`. Fiziksel cihaz kamera/GPS/push ve gerçek
posta teslimi bu kabulün kapsamı dışında. Geçici tarayıcı/önyüz kapatıldı;
fixture normal dispose ile kendi veritabanını temizledi.

## Aşama 3 — düzeltmeler ve yeniden kabul

`codex/acceptance-03-regression-fixes` tamamlandı. Üretim iş kuralları,
güvenlik kontrolleri, DB modeli veya cache süresi değiştirilmedi.

- QA-01/02: SQL fixture'lerine gerçek şemaya uygun işletme, sahip ve zaman
  dilimi eklendi. Yarışta bir geçiş commit ediyordu, ancak eksik işletme satırı
  yüzünden başarılı cevabın DTO'su üretilemiyordu; diğer geçişin concurrency
  reddi beklenen davranıştı. Bir başarı/bir conflict ve kalıcı/tenant-safe audit
  assertion'ları korundu; optimistic concurrency gevşetilmedi.
- QA-03: Tenant entity testi 18 türü isimleriyle karşılaştırıyor; hepsi için
  zorunlu TenantId, ops schema ve filter assertion'ları sürüyor. Reminder
  unique index'i ScheduleRevision dahil doğrulanıyor.
- QA-04: Üç kimlik reddi fixture'i geçerli `barber` kategorisi kullanıyor;
  yanlış parola/non-customer/mevcut owner reddi ve role değişmeme kontrolleri geçiyor.
- QA-05: Native/web Jest ortak ESM transform allowlist'ine
  `decode-uri-component` eklendi; gerçek AppScreen/router import'u mock'la gizlenmedi.
- QA-06: RNTL 14 async unmount/cleanup tamamlanmadan QueryClient.clear
  çalışıyordu. Sonradan unmount üç 60 saniyelik GC timer'ı yeniden kuruyordu.
  Cursor hook unmount'u await edildi; ekran fixture'leri önce cleanup, sonra
  cache clear yapıyor. Geçici async-hooks teşhisi yalnız sentetik testlerdeydi.
  Son normal Jest çalışması 20 saniyede exit 0; geç kapanış uyarısı/forceExit yok.

Odaklı arka yüz tekrarında 29/29, son toplu .NET çalışmasında **684/684** geçti:
Architecture 317, Domain 183, Infrastructure 184. SQL testleri atlanmadı.
Opt-in süreli yük testi ayrı çalıştırıldı (1/1); gerçek Gmail testi açıkça
hariç. Son native-preset **54 suite / 356 test**, web **1 suite / 4 test** geçti.
TypeScript ve projenin `expo lint --max-warnings 0` komutu exit 0.
Doğrudan bütün dizini tarayan ek ESLint denemesi generated `.expo/types/router.d.ts`
uyarısı verdi; resmi lint kaynak kapsamı kullanıldı, üretilmiş dosya/kurallar değiştirilmedi.

Ham kanıt: `artifacts/acceptance/regression/regression_*.trx`,
`artifacts/acceptance-native-clean.json`, `artifacts/acceptance-web-final.json`
ve `artifacts/acceptance-runtime-final.log`/`runtime-final.trx` (Git dışında).
Gerçek Ayarla DB ONLINE; 24 migration, 2 hesap, 1 işletme korundu. Salt okunur
son kontrolünde `Ayarla_*` test DB'si ve 5165/5185/8081 dinleyicisi yok.
Geçici browser/test/önyüz süreçleri normal kapanışla veya doğrulanmış PID ile kapatıldı.

## Sonraki talimat sınırı

Bu üç yerel kabul/düzeltme aşaması tamamlandı; son teslim/portföy düzeni
**yapılmadı**. Yeni geliştirme, sunucu açma veya test kendiliğinden başlamaz.
10k/100k sorgu-plan/IO/outbox ölçümü, gerçek cihaz kamera/GPS/push,
çoklu-instance ve Gmail gelen-kutusu teslimi geçmiş kabul edilmez; bunlar için
ayrı uygun ortam/kapsam ve kullanıcı talimatı gerekir. 7. paket hâlâ atlanmış,
halka açık yayın/ücretli altyapı hâlâ kapsam dışıdır.
