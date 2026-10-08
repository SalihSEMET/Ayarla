# E-posta akışları — 2026-10-07 devam kaydı

> Yeni ürün kararı — 2026-10-08: eğitim/portföy projesi, halka açılmayacak.
> Kullanıcı 7. paketi atlayıp 8. pakete izin verdi. Güncel operasyon geliştirmesi,
> migration ve çalışma sınırları: [8. adım devam/teslim kaydı](step-08-business-operations.md).
> Eski e-posta test izni sonraki adımlara taşınmaz; sunucular kapalı kalır.

> En son durum — 2026-10-08 e-posta hata düzeltmesi: 587/STARTTLS bağlantısı
> zaman aşımına uğruyordu; aynı kimlik bilgileri 465/TLS üzerinden doğrulandı.
> Güvenli port desteği, tanılama ve reset/refresh kilit sırası düzeltildi.
> Bu prompta özel izinle 324 test geçti (canlı Gmail testi dahil); 3 izole test
> e-postası ve kullanıcının bekleyen doğrulama e-postası SMTP tarafından kabul
> edildi. API ve frontend kapalı bırakıldı. 7. adım başlamadı. Ayrıntılar:
> [Güncel hata/test/teslim kaydı](account-email-delivery-fix-2026-10-08.md).
> Bundan sonraki promptlara bu özel test iznini taşıma.

> 2026-10-08 güncellemesi: Kullanıcının yeni sağladığı uygulama şifresi gizli
> girişle yerel User Secrets'e kaydedildi; API açılış ortamı dahil beş Gmail
> durumunun tamamı True okundu. Ayarla DB'si yedeklenip 19 migration ile temiz
> kuruldu; kullanıcı manuel kontrol için sunucuların açılmasını istedi.
> Güncel operasyon ve kurtarma yolu:
> [2026-10-08 kurulum/sıfırlama kaydı](development-database-reset-2026-10-08.md).
> Aşağıdaki eski kapalı yapılandırma notları tarihsel kayıttır; önceki okuma
> farkının kök nedeni hâlâ kanıtlanmış değildir. Agent SMTP/HTTP/UI testi yapmadı.

## Kullanıcı isteği ve sınırlar

7. adımdan önce gerçek Gmail doğrulama e-postaları ve e-postadaki kodla şifre
kurtarma akışı istendi. İş `codex/complete-account-email-flows` branch'inde.
Önceki hata prompt'una verilen test izni bu yeni işe taşınmıyor. Yerel davranış
testi, SMTP denemesi, gerçek e-posta ve HTTP/UI senaryosu çalıştırma. Derleme,
tip/lint kontrolü, kaynak incelemesi ve gerçek geliştirme şeması uygulaması izinli.
7. adım başlamadı. E-posta geliştirme kapanışında sunucular kapalıydı; sonraki
kullanıcı talimatıyla DB sıfırlandı ve manuel kontrol için sunucular açıldı.
Güncel operasyon: [development-database-reset.md](development-database-reset.md).

**E-posta geliştirme paketi tamamlandı; kullanıcı yerel kurulumu doğruladı.**
Kullanıcı gizli ayar girişinden sonra kendi PowerShell penceresinde güncel
`-CheckOnly` çıktısını paylaştı: GmailProvider, SenderConfigured,
ApplicationPasswordFormatValid, DeliveryEnabled ve RotationAcknowledged **True**.
Depo kimliği `ayarla-webapi-development`, dotnet hedefi standart Windows kurulumudur.
Bu çıktı kullanıcı tarafındaki yerel kurulumun kanıtıdır; şifre paylaşılmadı.
RotationAcknowledged kullanıcı beyanıdır, Google'dan iptal kontrolü değildir.

Agent'ın komutları aynı görünen dosya yolunda hâlâ eski, kapalı ayarları okuyor.
Bu iki okuma arasındaki farkın nedeni doğrulanmadı; profil/izolasyon/cache gibi
bir kök neden kesinmiş gibi sunulmaz. Kullanıcının salt-okunur çıktısı kurulum
teslim kaydı olarak kabul edildi; kod main'e teslim edilir. **Agent gizli ayarları
yeniden yazmadı, eski şifreyi etkinleştirmedi, SMTP'ye bağlanmadı.** Sonraki API
başlangıcında o sürecin etkin ayarları tekrar kontrol edilir; agent eski/kapalı
kaydı görürse sessizce açma veya mailin çalıştığını iddia etme. User Secrets'i
topluca listeleme, yeni şifreyi sohbette isteme/yazdırma.

## Yerel kayıt doğrulaması ve güvenli tanılama

- Ayar aracı artık başarı mesajından önce API'nin bu profilde okuyacağı dosyayı
  geri okuyup yazılan yedi ayarı (parola dahil) bellekte karşılaştırır. Eşleşme yoksa
  başarı bildirmez; hiçbir ayarın/parolanın gerçek değerini hata metnine koymaz.
- `.NET` environment-first User Secrets yol çözümlemesi kullanılır; alt süreç
  proje klasöründe başlar. Gizli stdin ve mevcut ayarları koruma yaklaşımı sürer.
- Yeni `tools/configure-gmail.ps1 -CheckOnly` modu salt-okunurdur: parola istemez,
  hiçbir ayarı değiştirmez, SMTP'ye bağlanmaz ve sunucu açmaz. Yalnız dosya yolu,
  dotnet yolu ve boolean durumları gösterir; JSON/parola/e-posta göstermez.
- Kullanıcı **başarı mesajını gördüğü aynı PowerShell penceresinde** `-CheckOnly`
  çalıştırdı ve yukarıdaki True çıktılarını paylaştı. Sırf agent'ın okuması farklı
  diye tekrar parola isteme. Profil/yol farkı kanıtlanmadan neden uydurma.
- Helper syntax/whitespace kontrolü başarılı; `-CheckOnly` yalnız mevcut ayarları
  okumak için kullanıldı. Yeni yazma/geri okuma dalı gerçek parola ile agent tarafından
  çalıştırılmadı; SMTP veya davranış testi yapılmış sayılmaz.

## Geliştirilen kod

- Müşteri ve yeni işletme sahibi hesabında kayıtla birlikte doğrulama linki/outbox
  hazırlanır. Mevcut kullanıcılar otomatik doğrulanmaz; kayıt transaction sınırı korunur.
- Şifremi unuttum: 6 haneli CSPRNG kod, 10 dakika süre, 5 kalıcı başarısız deneme,
  120 saniye yeniden gönderme sınırı. HMAC hash'i kullanıcı/challenge/purpose'a bağlı;
  ayrı 256-bit anahtar Data Protection ile korunur. Kod token tablosuna düz yazılmaz.
- Kod doğrulama tek seferlik 256-bit, 10 dakikalık **yalnız reset** yetkisi verir;
  parola/değrulama/security revision kontrolü aynı kullanıcı SQL kilidi altında.
  Başarısız deneme commit edilir; rollback ile sınırsız deneme açılmaz.
- Eski/yeni kod ve reset grantleri yeniden gönderimde iptal edilir. Şifre sıfırlama
  oturumları/linkleri iptal eder, kayıtlı e-postayı doğrular, güvenlik maili hazırlar.
  Aktif MFA korunur; otomatik login veya yeni zorunlu MFA yoktur.
- Generic forgot yanıtı bilinmeyen/limitli hesapları ifşa etmez. Challenge yanıtı
  gerçek/dummy UUID'nin eşit boyutlu, her seferinde farklı Data Protection şifreli
  alias'ıdır; ham ID gösterilmez. Cooldown'da geçerli kod aynı kayda yeni alias ile
  bağlanır; yeni mail gönderilmez ve deneme sayısı sıfırlanmaz. Böylece ekran
  yenilense bile aynı maildeki kod kullanılabilir. Tüketilmiş/süresi dolmuş kod için
  cooldown sonrası yenisi gerekir. Alias yalnız reset-code proof purpose'ında açılır.
- Üç aşamalı ön yüz, resend sayacı, parola tekrarı, hata/başarı ve abort temizliği.
  Reset grant yalnız bellekte; doğrulama linki token'ı URL'den alınarak bellekte tutulur.
- HTML + düz metin mail içerikleri; escaped HTML, dış resim/tracking/script yok.
  Eski link formatı kendi süresi dolana kadar desteklenir.
- Gizli stdin User Secrets aracı `-ApplicationPasswordRotated -EnableDelivery` ile
  açık canlı kullanım seçeneğine sahip. Varsayılan kapalıdır. Flag kullanıcı beyanı;
  Google şifre iptali kontrolü değildir. API rotation beyanı olmadan canlı Gmail'i reddeder.

## Şema ve güvenli kayıt

- Migration: `20261007120005_AddPasswordResetEmailCodes`.
- İleri SQL sadece `dbo.AccountSecurityTokens` tablosuna `FailedAttemptCount int
  NOT NULL DEFAULT 0` ve `ProtectedChallengeKey nvarchar(2000) NULL` ekler;
  mevcut hesap/randevu/mesaj kayıtlarını silmez veya yeniden yazmaz.
- Öncesinde SQL Server kendi yedek klasörüne COPY_ONLY, checksum yedeği aldı:
  `Ayarla_before_email_codes_20261007_8DFC0DAFCAFD4EED843C39DE4D2EC0CA.bak`.
  Restore testi yapılmadı; geri yükleme başarısı iddia edilmez.
- Migration gerçek `Ayarla` / `localhost\SQLEXPRESS` geliştirme DB'sine uygulandı.
  Salt-okunur migration kaydı ve iki kolon metaverisi doğrulandı.
- Regresyon spesifikasyonları: 6 SQL, 8 ayar/şablon/koruma, 3 istemci akışı. Yerelde
  **çalıştırılmadılar**. Otomatik CI açık; sonucu görülmeden başarı iddia etme.
- Derleme/tip/lint/PowerShell AST/EF model/whitespace nihai sonuçlarını bu turn'ün
  araç çıktıları ve teslim mesajından doğrula; kod yazılması test başarısı değildir.

Nihai statik kayıt: Release solution build **0 warning / 0 error**, TypeScript
`--noEmit`, istemci kaynak lint'i `--max-warnings 0`, PowerShell AST ve Git whitespace
başarılı. EF model kontrolünde bekleyen model değişikliği yok. Alias düzeltmesi
model alanlarını değiştirmez; migration aynı kalır. Hiçbir yerel test/SMTP/UI
çalıştırılmadı; otomatik CI sonucu görülmedi.

## Kapanış ve sonraki kullanıcı talimatı

1. Kod, migration ve kullanıcı tarafındaki kurulum kaydı tamamlandı. İngilizce
   commit'ler ve feature branch saklanır; non-force branch push + main merge/push
   yapılır, uzak SHA doğrulanır. Gerçek teslim SHA'sı son Git çıktısından okunur.
2. Ardından dur. 7. adıma kullanıcıdan ayrı izin almadan geçme. Sunucu durumunu
   yukarıdaki son operasyon kaydından ve port kontrolünden oku; kullanıcı istemeden
   başlatma/kapatma. Development owner yalnız e-posta/şifre
   giriş tercihi korunur; yeni MFA zorunluluğu ekleme.
3. Gerçek Google kimlik doğrulaması, SMTP kabulü ve alıcı posta kutusuna ulaşma
   **doğrulanmadı**. SMTP/gerçek mail testi veya HTTP/UI senaryosu için ayrıca izin
   gerekir; yerel test yasağı sürüyor. Kod teslimini geçen mail testi gibi sunma.
4. Kullanıcı API açılmasını isterse o süreçte etkin ayarların hangi durumu okuduğunu
   sırları göstermeden belirle. Kullanıcının doğru ayarları üzerine eski değer yazma.
   Canlı gönderim açık API başlayınca süresi dolmamış eski outbox e-postaları da
   gönderilebilir; üretime hazır veya inbox garantisi iddiası yoktur.

Ayrıntılı kurulum/operasyon: [account-email-setup.md](account-email-setup.md).
