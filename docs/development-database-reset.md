# Yerel geliştirme veritabanı sıfırlama — 2026-10-07

## Kullanıcı talimatı ve kapsam

Kullanıcı tüm proje veritabanının drop edilmesini ve sunucuların kendi manuel
kontrolü için açılmasını istedi. Yalnız `localhost\SQLEXPRESS` üzerindeki
**Ayarla** hedeflendi; SQL Server'ın diğer veritabanları ve yerel User Secrets
değiştirilmedi. 7. adım başlamadı. Bu operasyonun kayıt branch'i
`codex/reset-development-database`; önemli kayıt İngilizce commit ile main'e
non-force teslim edilir.

## Kurtarma kaydı ve silinenler

- Hedef instance ve Ayarla'nın ONLINE/MULTI_USER durumu salt-okunur denetlendi.
- Silme öncesi SQL Server kendi yedek klasörüne COPY_ONLY + CHECKSUM yedeği aldı:
  `C:\Program Files\Microsoft SQL Server\MSSQL17.SQLEXPRESS\MSSQL\Backup\Ayarla_before_manual_reset_20261007_02A5A0C94C2B4894AEDE26A2ED91CDC5.bak`.
- `RESTORE VERIFYONLY ... WITH CHECKSUM` yedeği geçerli bildirdi. Bu bir geri
  yükleme provası veya uygulama testi değildir; restore başarısı iddia edilmez.
- Yedek kaydı ayrıca msdb'de kontrol edildikten sonra yalnız `[Ayarla]` SINGLE_USER
  + ROLLBACK IMMEDIATE ile bağlantıları kapatılarak DROP edildi. Eski hesap,
  işletme, çalışan, randevu, mesaj, oturum ve bekleyen outbox kayıtları silindi.
  Geri dönüş gerekirse yukarıdaki yedek korunuyor; kullanıcı istemeden restore etme.
- Mevcut EF migration'ların tamamı aynı Ayarla geliştirme DB'sini yeniden kurdu:
  19 migration, sonuncusu `20261007120005_AddPasswordResetEmailCodes`.
- Sunucu açılmadan önce salt-okunur tablo satır metaverisinde sadece
  `dbo.__EFMigrationsHistory` (19) ve migration'ın teknik
  `dbo.AccountEmailDeliveryStates` başlangıç kaydı (1) vardı. Kullanıcı/işletme/
  randevu/mesaj kaydı, demo hesap veya admin hesabı eklenmedi. Hangfire başlangıcı
  kendi teknik şemasını ve recurring job kayıtlarını sonradan oluşturur.

## Sunucu açılışı ve doğrulama sınırı

- Mevcut main uygulama kodu (`bfc265f`) Release derlendi: 0 warning / 0 error.
  Kaynak davranışı değişmedi, test çalıştırılmadı.
- API: `http://localhost:5165`, Development HTTP profile, boş Ayarla DB'si.
  JWT/mesai QR imzalama anahtarları CSPRNG ile yalnız bu sürecin ortamına üretildi;
  Git'e, diske veya terminal çıktısına yazılmadı. User Secrets korunuyor.
- Ön yüz: `http://localhost:8081`, Expo web/localhost;
  `EXPO_PUBLIC_API_URL=http://localhost:5165`, Metro cache yeniden kuruldu.
- Açılış logları ve yetkili salt-okunur port/proses kontrolü iki dinleyiciyi
  doğruladı. Bu açılışta API PID 18784, node PID 16736; sonradan durdururken
  PID'lerin hâlâ aynı Ayarla executable/portuna ait olduğunu yeniden kontrol et.
- API mevcut EF global query filter/required navigation ve business status
  sentinel model uyarılarını logladı; bu açılış talimatında model düzeltmesi yapılmadı.
- HTTP/API/UI senaryosu, test verisi, SMTP bağlantısı veya agent e-posta denemesi
  yapılmadı. Kullanıcı manuel kontrol edecek. Sunucular kullanıcı istemeden
  kapatılmaz; bir sonraki turn'de açık oldukları yeniden kontrol edilir.
- Tüm eski hesaplar silindiği için kullanıcı yeniden kayıt olmalı. Tarayıcıdaki
  eski oturum açık görünürse çıkış yapıp yeni hesap oluşturmalı.

## E-posta sınırlaması

Kullanıcının kendi PowerShell `-CheckOnly` çıktısı gönderim/rotation durumunu True
gösteriyor; agent'ın bu API'yi başlatan komut ortamı aynı görünen yolda hâlâ
DeliveryEnabled=False, RotationAcknowledged=False okuyor. Kaynak farklılığı
doğrulanmadı. Eski şifreyi açmak için flag override veya credential yeniden yazımı
yapılmadı. Bu açılışta gerçek Gmail gönderiminin hazır/başarılı olduğu iddia edilmez.
E-posta manuel kontrolünden önce API sürecinin doğru yerel ayarları okuması ayrıca
çözülmeli; şifreyi sohbette veya `user-secrets list` çıktısıyla isteme.

Ayrıntı: [E-posta devam kaydı](account-email-resume.md).
