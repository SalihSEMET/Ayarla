# E-posta akışları — 2026-10-07 devam kaydı

## Kullanıcı isteği ve sınırlar

7. adımdan önce gerçek Gmail doğrulama e-postaları ve e-postadaki kodla şifre
kurtarma akışı istendi. İş `codex/complete-account-email-flows` branch'inde.
Önceki hata prompt'una verilen test izni bu yeni işe taşınmıyor. Yerel davranış
testi, SMTP denemesi, gerçek e-posta ve HTTP/UI senaryosu çalıştırma. Derleme,
tip/lint kontrolü, kaynak incelemesi ve gerçek geliştirme şeması uygulaması izinli.
7. adım başlamadı; sunucular kapalı tutulur.

Kullanıcı ilk olarak eski, sohbette paylaşılmış Gmail uygulama şifresini henüz
değiştirmediğini bildirdi; ardından gizli yerel girişi tamamladığını ve aracın
`Gmail settings saved. Delivery is ENABLED for the next API start.` sonucunu
verdiğini söyledi. Buna rağmen agent'ın gerçek Windows profilinde okuduğu API
User Secrets dosyası 2026-10-06 tarihli: Gmail provider, sender, 16 karakterlik
parola ve localhost client URL mevcut; gönderim kapalı, rotation beyanı yok.
Kullanıcının terminali ile API'nin ayar hedefi arasındaki uyuşmazlık henüz açıklanmadı.
Bu eski kaydı sessizce etkinleştirme; yeni şifreyi sohbette isteme/yazdırma.
Google kimlik doğrulaması yapılmadı. User Secrets'i topluca listeleme.

## Yerel kayıt uyuşmazlığı — sıradaki kontrol

- Ayar aracı artık başarı mesajından önce API'nin bu profilde okuyacağı dosyayı
  geri okuyup yazılan yedi ayarı (parola dahil) bellekte karşılaştırır. Eşleşme yoksa
  başarı bildirmez; hiçbir ayarın/parolanın gerçek değerini hata metnine koymaz.
- `.NET` environment-first User Secrets yol çözümlemesi kullanılır; alt süreç
  proje klasöründe başlar. Gizli stdin ve mevcut ayarları koruma yaklaşımı sürer.
- Yeni `tools/configure-gmail.ps1 -CheckOnly` modu salt-okunurdur: parola istemez,
  hiçbir ayarı değiştirmez, SMTP'ye bağlanmaz ve sunucu açmaz. Yalnız dosya yolu,
  dotnet yolu ve boolean durumları gösterir; JSON/parola/e-posta göstermez.
- Kullanıcıdan **başarı mesajını gördüğü aynı PowerShell penceresinde** `-CheckOnly`
  çıktısı istenir. Profil/yol farkı kanıtlanmadan neden uydurma veya parola tekrar
  girilmesini isteme. Hedef uyuşmazlığı çözülmeden main teslimi bekler.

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

## Sıradaki gerekli kullanıcı işlemi

1. Önce yukarıdaki salt-okunur `-CheckOnly` çıktısıyla kayıt hedefini karşılaştır.
2. Doğru hedef belirlenince gerekiyorsa kullanıcı kendi terminalinde eski şifrenin
   iptal edildiğini ve replacement kullanıldığını teyit ederek mevcut sender ile
   `-ApplicationPasswordRotated -EnableDelivery` çalıştırır. Yeni şifre yalnız
   **gizli girişe** yazılır. Gerçek sender/parola bu belgeye veya Git'e konmaz.
3. Geri okuma doğrulaması ve sırları göstermeyen boolean kontrolü tamamlanır.
   SMTP/gerçek mail testi için ayrıca açık izin gerekir. Kullanıcı istemeden sunucu açma.
   API açıldığında süresi dolmamış önceki outbox e-postaları da gönderilebilir.
4. Aktivasyon tamamlandıktan sonra işin branch/main teslimini non-force yap,
   uzak SHA'yı doğrula ve dur. Öncesinde anlamlı İngilizce commit'ler ve branch
   checkpoint'i saklanır; **main'e teslimi/canlı e-posta işini tamamlanmış sayma**.
5. 7. adıma kullanıcıdan ayrı izin almadan geçme. Önceki Development owner
   yalnız e-posta/şifre giriş tercihi korunuyor; yeni MFA zorunluluğu ekleme.

Ayrıntılı kurulum/operasyon: [account-email-setup.md](account-email-setup.md).
