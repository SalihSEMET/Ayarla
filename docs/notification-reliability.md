# Bildirim güvenilirliği — geliştirme ve devam notu

2026-10-06. Başlangıç main: `dcfd3b7`.
Branch: `codex/step-04-notification-reliability`.
Kapsam yol haritasındaki **4 — Bildirim güvenilirliği** ana adımıdır.

## Güncel kurallar

- Kullanıcı bu ana adım için izin verdi; adım 5 için izin yoktur.
- Her ana adım ayrı `codex/` branch'inde; önemli alt işler İngilizce commit.
- Tamamlanan ana adım main'e merge/push edilir, remote doğrulanır ve durulur.
- Ana adımlar bitene kadar yerel test, Jest, `dotnet test`, test içeren `verify`,
  manuel HTTP/UI senaryosu ve cihaz teslim denemesi yapılmaz.
- GitHub otomatik CI testleri açık kalır. Test kodu/sözleşmeleri CI için korunur;
  derleme ve statik kontroller davranış testinin yerine geçmiş sayılmaz.
- Limit yeterli değilse uyarı ve checkpoint bırakılır. Başlangıç kullanım %29,
  kalan %71; kesin maliyet garantisi değildir.
- Sırlar ve kişisel kullanıcı verileri Git'e yazılmaz. Geçerli DB kullanıcı
  kayıtlarına test hesabı/verisi eklenmez; sunucular kullanıcı istemedikçe açılmaz.

## Geliştirme paketleri

- [x] 4.1 Cihaz kaydı retry/token rotation, tekrar gösterim engeli ve güvenli hedef URL.
- [x] 4.2 Kullanıcı bazlı genel inbox, okundu bilgisi, cursor sayfalama ve unread count.
- [x] 4.3 İşlemle birlikte kaydedilen kanal bazlı outbox, lease ve kontrollü retry.
- [x] 4.4 Expo ticket/receipt saklama, cihaz pasifleştirme ve teslim sonucunu ayırma.
- [x] 4.5 Randevu/sıra/sohbet üreticileri, ortak inbox UI/badge ve bildirim tercihleri.

## Doğrulama durumu

Geliştirme tamamlandı. Bu ana adımda yerel test çalıştırılmadı; başarılı test veya
gerçek cihaz teslimi iddiası yoktur. GitHub CI sonucu yerel test sonucu olarak
yazılmayacak. API ve web sunucuları kapalı tutuldu.

4.1 checkpoint: TypeScript `tsc --noEmit` geçti. ESLint, mevcut node_modules
içindeki eksik `@babel/helper-validator-identifier` nedeniyle başlayamadı;
frozen-lockfile/ignore-scripts kurulum bağımlılığı henüz onarmadı. Test yok.
Native tekrar gösterim koruması kullanıcıya bağlı, süre/adet sınırlı bir SecureStore
indeksidir; işletim sistemi arka plan gösterimi için exactly-once garantisi değildir.

Backend checkpoint: genel inbox / tercihler / outbox / push receipt tabloları ve
`20261006065320_AddDurableNotificationInbox` migration'ı oluşturuldu. Üreticiler
SaveChanges öncesi projeksiyonla iş kaydıyla aynı transaction'a katılır. Unique
recipient+source key ile tekrarlar engellenir; Users FK'sı kullanılmayarak booking
user/employee kilit sırasına ters kilit eklenmez. Legacy import geçmişi bildirilmez.

Kanal kayıtları 2 dakika lease, 8 deneme, exponential backoff+jitter kullanır.
SignalR ve Expo bağımsızdır; yeni kanallar ayrı adapter/outbox kanalı olarak
eklenmelidir (e-posta/SMS gönderimi bu adımda yok). Expo ticket kabulü ile
APNs/FCM provider kabulü ayrı kayıttır; hiçbiri gerçek cihaz gösterim garantisi
değildir. Receipt ilk 15 dakika sonra, 24 saate kadar sorgulanır. Eski receipt,
başka kullanıcıya geçen/dönen token'ı fingerprint+recipient+rowversion korumasıyla
pasifleştiremez. Token / mesaj içeriği sağlayıcı hata loglarına yazılmaz.

Chat push yalnız foreground inbox bağlantısı olmayan alıcı için planlanır;
presence process-local'dir, dağıtık presence ölçek adımının kapsamıdır. Inbox
her durumda korunur. Reminder'ın legacy Delivered durumu artık kalıcı kuyruğa
kabul anlamındadır; fiziksel teslim değil. Yeni kullanıcı kutusu `/notifications`.

CI için kullanıcı izolasyonu, transaction rollback, cursor, ticket/receipt,
geç token pasifleştirme, tercihler ve URL/dedup regresyon kodları eklendi.
Yerelde yalnız tüm solution derlemesi (0 uyarı/hata), TypeScript ve lint çalıştı.
Lint Windows junction erişimiyle çalıştırıldığında geçti; bağımlılık/lockfile
değişikliği gerekmedi.

## Kapanış / devam

- `20261006065320_AddDurableNotificationInbox` yerel SQL Server Ayarla DB'sine
  uygulandı. İlk sandbox bağlantısı TLS erişim hatası verdi; izinli Windows
  ortamında aynı komut başarılı oldu. Şifreleme ayarları değiştirilmedi.
- Yalnız schema migration'ı uygulandı; yerel test hesabı/verisi oluşturulmadı.
- Bildirim kutusu tüm oturum rollerinde `/notifications` adresinden açılır.
  Ortak sayaç, cursor sayfalama, okundu/tümünü okundu, cihaz izinleri ve
  randevu/sıra/sohbet tercihlerinin UI'ı eklendi. Tercihler realtime üzerinden
  gösterilen yerel cihaz uyarılarına da uygulanır; inbox kayıtları korunur.
- Sohbet açıldığında kullanıcının ilgili konuşma bildirimleri okundu yapılır;
  query cache/session epoch korumaları bütün yeni sorgularda korunur.
- Reschedule bildirimi zaman değişimini yakalar; yeni reschedule iş akışı
  geliştirilmedi. Henüz olmayan owner/employee appointment URL'leri yerine
  mevcut portal ana sayfaları hedeflenir. Bildirim erişim modunu sessizce değiştirmez.
- Son limit kontrolü %33 kullanılmış / %67 kalmış, olağan kullanım açık.
- İngilizce commit'ler: `4b599a5` cihaz kaydı/dedup, `14c6d27` inbox/outbox/receipt;
  istemci ve kapanış commit'leri bu nottan sonraki Git geçmişinde yer alır.
- Adım 5 izinsiz başlamaz. Toplu yerel testler yalnız ana adımlar sonrasında
  kullanıcının talimatıyla yapılır. GitHub CI değiştirilmedi ve otomatik çalışır.

Kaynaklar: [Expo SDK 57 notifications](https://docs.expo.dev/versions/v57.0.0/sdk/notifications/),
[Expo ticket/receipt sözleşmesi](https://docs.expo.dev/push-notifications/sending-notifications/).
