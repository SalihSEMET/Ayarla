# Gmail kurulumu ve temiz geliştirme veritabanı — 2026-10-08

## Kapsam ve çalışma kuralları

Kullanıcı yeni Gmail uygulama şifresinin yerel sisteme kaydedilmesini, proje
veritabanının tamamen sıfırlanmasını ve API/frontend'in kendi manuel kontrolü
için açılmasını istedi. Operasyon branch'i:
`codex/reset-gmail-and-development-database`. 7. adım başlamadı.

Otomatik davranış testi, SMTP denemesi, test e-postası veya HTTP/UI senaryosu
çalıştırılmadı. Uygulama kaynak kodu değiştirilmedi. Gerçek e-posta gönderimini
kullanıcı manuel kontrol edecek; sunucular kullanıcı istemeden kapatılmamalı.

## Gmail ayarları

- Kullanıcının açıkça sağladığı yeni uygulama şifresi mevcut
  `tools/configure-gmail.ps1` aracına gizli giriş ile verildi. Şifre komut
  argümanına, proje dosyasına, günlüğe veya Git'e yazılmadı.
- Yalnız .NET User Secrets deposundaki ilgili e-posta ayarları güncellendi;
  ilgisiz gizli ayarlar korundu. Depo kimliği `ayarla-webapi-development`.
- Araç yazdığı yedi ayarı bellekte geri okuyup eşleştirdi. Sonraki bağımsız
  `-CheckOnly` okumasında GmailProvider, SenderConfigured,
  ApplicationPasswordFormatValid, DeliveryEnabled ve RotationAcknowledged
  değerlerinin tamamı **True** idi. API'yi başlatan komut ortamında da aynı
  kontrol tekrarlandı; e-posta ortam değişkeni override'ı bulunmadı.
- Önceki kayıtlardaki agent ortamında False / kullanıcı ortamında True farkı,
  bu operasyonun yeni yerel kayıt işlemi sonrasında görülmedi. Önceki farkın
  tarihsel kök nedeni kanıtlanmış değildir.
- STARTTLS, sertifika doğrulaması ve diğer gönderim güvenlik kontrolleri
  değiştirilmedi. RotationAcknowledged kullanıcı beyanıdır; Google hesabından
  eski şifrenin iptal edildiği denetlenmedi. Yeni şifre de sohbette paylaşıldığı
  için yayına çıkmadan önce gizli giriş ile tekrar değiştirilmelidir.
- User Secrets geliştirme içindir ve diskte şifreli değildir. Yapılandırma
  doğrulaması Google kimlik doğrulaması veya gelen kutusuna teslim kanıtı değildir.

## Veritabanı silme ve yeniden kurma

- Hedef salt-okunur kontrol edildi: `localhost\SQLEXPRESS` (SQL Server adı
  `MrDark\SQLEXPRESS`), yalnız **Ayarla**, ONLINE / MULTI_USER.
- Silme öncesinde COPY_ONLY + CHECKSUM yedeği alındı:
  `C:\Program Files\Microsoft SQL Server\MSSQL17.SQLEXPRESS\MSSQL\Backup\Ayarla_before_manual_reset_20261008_FCB6832D7F914D4FBB6DD8A8D32426DD.bak`.
  SQL Server `RESTORE VERIFYONLY ... WITH CHECKSUM` yedeği geçerli bildirdi;
  msdb yedek kaydı da kontrol edildi. Geri yükleme provası yapılmadı.
- Yedek kaydı ve beklenen instance yeniden denetlendikten sonra yalnız
  `[Ayarla]`, SINGLE_USER / ROLLBACK IMMEDIATE ile DROP edildi. Diğer
  veritabanlarına dokunulmadı.
- Önceki tüm hesap, işletme, çalışan, randevu, mesaj, oturum ve bekleyen
  e-posta kayıtları silindi. Kurtarma gerektiğinde yukarıdaki yedek korunuyor;
  kullanıcı istemeden geri yükleme yapma.
- Release derlemesi başarılı oldu. `dotnet ef database update`, aynı
  geliştirme bağlantısında 19 migrationın tamamını baştan uyguladı; sonuncusu
  `20261007120005_AddPasswordResetEmailCodes`.
- API açılmadan önce tablo satır metaverisi yalnız `dbo.__EFMigrationsHistory`
  (19) ve `dbo.AccountEmailDeliveryStates` (1) kayıtlarını gösterdi. Uygulama
  tablolarına kullanıcı/demo verisi eklenmedi. Hangfire açılışta kendi teknik
  `jobs` şemasını ve görev kayıtlarını oluşturur.

## Manuel kontrol için açılış

- API hedefi: `http://localhost:5165`, Development HTTP profili, Release / no-build.
  Açılış günlüğü dinleyiciyi doğruladı. JWT ve mesai QR imza anahtarları CSPRNG ile
  yalnız API komut sürecinin ortamına üretildi; diske veya çıktıya yazılmadı.
- Frontend hedefi: `http://localhost:8081`, Expo web / localhost / temiz Metro cache;
  `EXPO_PUBLIC_API_URL=http://localhost:5165`.
- Açılış günlükleri ve salt-okunur port/proses metaverisi iki dinleyiciyi
  doğruladı: API PID `28056`, frontend node PID `12780`. Sonraki durdurma
  talimatında bu PID'lerin hâlâ aynı Ayarla süreçlerine ait olduğunu yeniden
  doğrula; başka kullanıcı süreçlerini kapatma.
- Eski tarayıcı oturumları artık silinmiş hesaplara aittir. Kullanıcı çıkış
  yapmalı veya gizli pencerede yeni hesap oluşturmalıdır.

Bu kayıt İngilizce commit ile branch'e, ardından non-force merge/push ile main'e
teslim edilir. Yerel Gmail şifresi ve veritabanı yedeği Git'e eklenmez.
