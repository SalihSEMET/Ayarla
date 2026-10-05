# Adım 4 tamamlanma ve kurtarma kaydı

Bu ana adımın ardından işletme kaydındaki konum bekleme hatası ayrı bir ara
düzeltmeyle giderildi. En son durum ve kapalı sunucularla ilgili devam notu
[işletme kaydı düzeltme kaydındadır](business-registration-verification-fix.md).
Sıradaki ana adım hâlâ **4 — Bildirim güvenilirliği**dir.

2026-10-05 tarihinde konuşmadaki dördüncü ana adım, yol haritasındaki
**3 — Canlı sıra yaşam döngüsü** tamamlandı. Çalışma branch'i
`codex/step-04-queue-lifecycle`, başlangıç `main` commit'i `07292c6` idi.

## Teslim edilenler

- Availability ve Join aynı yarı açık çalışma penceresini kullanıyor: işletme
  saatleri, çalışanın tarihli programı ve günlük/split-day politika kesişimi.
- Pencerenin UTC bitişi katılımda kaydediliyor; kapanış, program kısaltma ve
  politika kapatma bekleyen/çağrılan sıraları expire ediyor.
- Tekrar çağırma, gelmedi kapatma ve sıranın sonuna alma API/UI aksiyonları eklendi.
  Bilet numarası korunurken monoton bekleme zamanı sıra düzenini belirliyor.
- Çağrı timeout'u varsayılan 5 dakika; yeni çağrı/tekrar çağrı deadline'ı pencere
  sonunu geçmiyor. Timeout `NoShow`, kapanan pencere `Expired` olarak gösteriliyor.
- Her dakika Hangfire ve okuma/aksiyon sırasında lazy reconciliation eski
  Waiting/Called kayıtlarını kapatıyor; Serving otomatik kapanmıyor.
- Çalışan başına, farklı hizmet/tarih/periyotlarda da tek Called/Serving kuralı
  SQL unique index ve transaction kilitleriyle korunuyor. Önceki günden kalan
  Serving varsayılan personel listesinde tamamlanabilir.
- Join kilit sırası `customer -> business -> employee`; policy ve lifecycle
  işlemleri business/employee kilitlerini paylaşıyor. Kilit altında Users
  okumaları kaldırılarak randevu rezervasyonlarıyla lock inversion kapatıldı.
- Tahmini bekleme, devam eden hizmetin kalan süresini ve buffer'ı kullanıyor.
- İstemci 30 saniyelik foreground yenilemesi, tam query-key ile 409 refresh,
  kapalı katılım nedenleri ve ayrı NoShow/Expired geçmiş etiketleri kullanıyor.
- Expo SDK 57'nin 19 doğrudan paketinin patch sürümleri uyumlu hale getirildi;
  React/React Native ve diğer doğrudan bağımlılık sürümleri korunuyor.

## Veritabanı

`20261005183550_CompleteQueueLifecycleIntegrity` migration'ı yerel
`localhost\SQLEXPRESS` üzerindeki `Ayarla` veritabanına uygulandı.
Legacy kayıtların bekleme/çağrı/expiry zamanları backfill edilir; eski kayda
uydurma çalışma penceresi yazılmaz, ilk reconciliation mevcut kuralları çözer.
Bir çalışan için birden fazla eski Called/Serving varsa yükseltme `51021` ile
durur. NoShow kaydı varken eski modele rollback `51022` ile engellenir.

## Doğrulama

- Release solution build: 0 uyarı, 0 hata.
- Domain: 172/172; Architecture: 64/64.
- Infrastructure: gerçek SQLEXPRESS ile 92 test; SQL testleri atlanmadan çalışır.
- Yeni queue migration senaryoları: 5/5 (backfill, constraint, preflight ve rollback).
- Normal çevrimiçi `pnpm verify`: paket uyumu, typecheck, lint ve 186/186 Jest testi;
  36 suite başarılı.
- Expo web export: 87 statik route.
- EF model ile son migration arasında bekleyen fark yok.

Windows Application Control, solution testleri sandbox dışından toplu çalışırken
Domain theory keşfinde DLL yüklemeyi engelledi. Güvenlik ayarı değiştirilmedi;
Domain paketi normal sandbox ortamında 172/172, SQL gerektiren Infrastructure
paketi ayrı yükseltilmiş süreçte doğrulandı.

## Kaydedilen önemli commitler

- `c1c4cda` — `feat(queue): enforce temporal lifecycle transitions`
- `129620c` — `feat(queue): validate admission and reconcile service queues`
- `edec494` — `chore(client): align Expo SDK 57 patch dependencies`
- `bfdb99d` — `feat(client): add live queue lifecycle controls`

Kapanış dokümanları ve ana adım merge'i bu commitlerden sonra kaydedilir.

## Kesinti sonrası kontrol

1. `git status --short --branch` ile çalışma ağacını kontrol et.
2. `main` ile `origin/main` SHA'larının eşit olduğunu ve bu çalışma branch'inin
   `main` geçmişinde olduğunu doğrula; gerektiğinde önce `git fetch origin` yap.
3. Yerel `Ayarla` DB migration geçmişinde
   `20261005183550_CompleteQueueLifecycleIntegrity` kaydını doğrula.
4. Sıradaki ana adım **4 — Bildirim güvenilirliği**. Kullanıcının açık izni
   gelmeden başlama. İlk alt paket 4.1: reminder/push deduplication, hedef URL,
   push kayıt retry ve Expo token değişimi.

## Devam eden çalışma kuralları

- Her ana adım için yeni `codex/` branch açılır.
- Önemli alt işler sektör standardında İngilizce commit ile kaydedilir.
- Ana adım doğrulanıp `main`e birleştirilir ve GitHub'a push edilir; ardından
  kullanıcının kontrolü ve sonraki adım izni için durulur.
- Limit adımı karşılamayacak kadar azalırsa kullanıcı uyarılır; checkpoint ve
  kurtarma notu bırakılır. Kullanım sayacı kontrol edilir, kesin maliyet
  öngörüsü varmış gibi söz verilmez.
- Kapsam dışına çıkılmaz; regression, migration ve ilgili istemci verify
  kontrolleri yapılır. Sırlar ve gerçek kullanıcı verileri repoya yazılmaz.
- İstemci kodundan önce `apps/ayarla-client/AGENTS.md` gereği Expo'nun tam
  `v57.0.0` dokümanı okunur.

Bildirim teslimi mevcut push kanalıyla best-effort çalışıyor. Transactional
outbox ve kalıcı genel inbox sıradaki Bildirim güvenilirliği paketinin kapsamıdır.
