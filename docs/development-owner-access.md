# İşletme hesabı için geçici geliştirme girişi

## Kullanıcı isteği — 2026-10-06

Kullanıcı işletme hesabında zorunlu e-posta doğrulamasını şimdilik kaldırarak
e-posta ve şifreyle giriş yapmak istedi. Owner panelini hem e-posta doğrulaması
hem MFA kurulumu engelliyordu. Bu iki zorunlu account-assurance kapısı yalnız
Development ortamında geçici gevşetildi. Başvuru/yayın doğrulaması kaldırılmadı.

## Ayar ve sınırlar

`Ayarla.WebAPI/appsettings.Development.json`:

```json
"BusinessOwnerAccess": {
  "RequireVerifiedAccount": false
}
```

Varsayılan değer `true`dur. Development dışında `false` verilirse API başlangıcı
reddedilir. Gereksinimi geri açmak için ayarı `true` yapıp API'yi yeniden başlat;
istemci oturumunu da yenile. Üretim/beta kabulünde hesap doğrulaması yeniden
zorunludur ve ertelenmiş güvenlik senaryoları ayrıca doğrulanmalıdır.

- Owner API policy'leri, randevu/sıra personel policy'leri, sohbet ve canlı hub
  oturum denetimi aynı sunucu ayarını kullanır. Rol, tenant, aktif session-family,
  security revision, süre ve askıya alma kontrolleri korunur.
- Auth yanıtı `businessOwnerAssuranceRequired` bilgisini taşır. Panel/güven merkezi
  bu bilgiye göre davranır; eski API yanıtında eksik alan `true` kabul edilir.
  Bu istemci alanı sunucunun yetkilendirme kararını değiştiremez.
- SuperAdmin ve owner+SuperAdmin birleşik oturumları hâlâ doğrulanmış e-posta ve
  MFA gerektirir. Admin yayın onayı, gerçek owner e-posta/MFA ve bağımsız işletme
  kanıtı kuralları değiştirilmez. Çalışan daveti alıcısının doğrulaması korunur.
- Gerçek `EmailVerifiedAtUtc`, MFA sırları ve doğrulama claim'leri taklit edilmez.
  Önceden etkinleştirilmiş MFA'nın giriş kodu zorunluluğu korunur; yalnız yeni MFA
  kurma zorunluluğu owner panelinden kalkar. Parola/lockout kuralları korunur.
- Veritabanı migration'ı veya kullanıcı verisi değişikliği gerekmedi.
  Gmail gönderimi kapalı kalır; canlı e-posta gönderilmedi.

## Kontrol ve teslim

Branch: `codex/temp-owner-password-access`.
Kod commit'i: `ef87c4b` (`feat(auth): allow development owner access without account verification`).

Release çözüm derlemesi 0 warning/error, TypeScript ve lint kontrolleri başarılı.
Policy/config ve istemci assurance regresyon spec kaynakları eklendi ve derlendi;
yerel davranış testi, HTTP/UI senaryosu, test DB'si veya SMTP kontrolü çalıştırılmadı.
GitHub otomatik CI açık kaldı; sonucu gözlenmeden başarılı sayılmaz.

API yeni Release koduyla `http` launch profile üzerinde yeniden başlatıldı.
Başlatma logu Development-only gevşetmenin etkin olduğunu ve 5165 portunu
gösterdi. Ön yüz 8081 üzerinde açık tutulur. Yerel imza anahtarları süreç ömrüyle
sınırlı olduğundan API yeniden başlangıcında eski access token'lar geçersizdir;
kullanıcı sayfayı tam yenileyip yeniden giriş yapmalıdır. Gerçek giriş sonucu
kullanıcı kontrolüne bırakılır.

İngilizce commit'ler feature branch ve main'e gönderilir, uzak SHA doğrulanır ve
durulur. Ana yol haritası sırası değişmez; 7. adım için izin verilmedi.
