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

Çalışıyor. Ham TRX/Jest çıktıları Git dışında `artifacts/acceptance*` altında.
İlk istemci denemesi sandbox transform-cache `EPERM` nedeniyle testleri hiç
çalıştıramadı; bu uygulama hatası olarak sayılmadı. Normal Windows ortamında,
proje içi önbellekle tekrarlandı. Başarısız testler üçüncü aşamada ele alınacak;
bu ilk ölçüm sıfır hata kabulü değildir.

## Aşama 2 — sonuçlar

Henüz tamamlanmadı.

## Aşama 3 — düzeltmeler ve yeniden kabul

Henüz tamamlanmadı.
