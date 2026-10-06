# Yerel web API bağlantısı düzeltmesi

## Kapsam ve kök neden — 2026-10-06

Kullanıcı işletme kayıt ekranında şehir listesi yüklenemediğini ve
`Sunucuya ulaşılamadı` hatasını bildirdi. API `http` launch profiliyle
`http://localhost:5165` üzerinde dinliyordu. Ön yüz yeniden açılırken daha önce
kullanılan `EXPO_PUBLIC_API_URL=http://localhost:5165` süreç ayarı aktarılmadı.
İstemci, eski `https://localhost:7181` varsayılanına dönerek açık olmayan HTTPS
portuna bağlanmaya çalıştı. Kaynak/launch profile ve dinleyen port incelemesi
bu uyumsuzluğu gösterdi; hatayı kullanıcı interneti veya SQL Server'a bağlayan
bir bulgu yoktu.

## Uygulanan değişiklik

- Yalnız development web bundle'ı `localhost`, `127.0.0.1` veya `[::1]` üzerinden
  açıldığında ve API ayarı yok/boş olduğunda `http://localhost:5165` varsayılır.
- Açık `EXPO_PUBLIC_API_URL` değeri önceliklidir. HTTPS değeri HTTP'ye çevrilmez.
  Native/production varsayılanı ve native cleartext izinleri değiştirilmez.
- HTTP loopback API host'u yerel tarayıcı host'uyla eşleştirilir. Önceden uzak
  HTTP API adreslerini de localhost'a yönlendirebilen host değişimi artık yalnız
  loopback API adreslerine uygulanır.
- `.env.example` ve istemci README'sindeki yerel web kurulumu API'nin `http`
  launch profiliyle hizalandı. HTTPS profili, native cihaz ve üretim adresi
  gereksinimleri ayrı belirtildi.
- API adresi çözümlemesi için regresyon spec kaynağı eklendi: üç loopback host,
  boş ayar, açık HTTPS/uzak API, native/production sınırı ve geçersiz adresler.
  Yerel test çalıştırılmadı.

## Çalışma kuralları ve teslim

Bu ara düzeltme `codex/fix-local-api-connection` branch'inde geliştirilir;
önemli parçalar İngilizce Conventional Commit ile kaydedilir, ardından `main`e
gönderilir. Ana yol haritası sırası değişmez; 7. adım için izin yoktur.

Kullanıcının test duraklatma kuralı sürer. Yalnız TypeScript/lint ve kaynak
kontrolleri yapılır; Jest, `dotnet test`, HTTP/UI senaryoları, test DB'si ve SMTP
kontrolü çalıştırılmaz. GitHub otomatik CI değiştirilmez; sonucu ayrıca
gözlenmediyse başarılı kabul edilmez. Gerçek kayıt sonucu kullanıcı kontrolüne
bırakılır. Gmail gönderimi kapalı kalır.

Kullanıcı kontrolü için mevcut HTTP API korunur ve Expo ön yüzü açık API ayarıyla
yeniden başlatılır. API imza anahtarları/oturumları bu düzeltmede değiştirilmez.
Adres değişikliğinden önceki bundle'ı temizlemek için sayfa tamamen yenilenmelidir.
Statik kontrol sonuçları ve kesin Git teslim SHA'sı son teslim kaydında belirtilir.

## Son kontrol ve devam noktası

- `pnpm --dir apps/ayarla-client typecheck`: başarılı, exit code 0.
- `pnpm --dir apps/ayarla-client lint`: başarılı, exit code 0.
- `git diff --check`: başarılı. Regresyon spec dosyası tip/lint kontrolüne dahildir;
  Jest çalıştırılmadı.
- Kod commit'i: `7f5f0f6` (`fix(client): align local web API with HTTP launch profile`).
- Mevcut API süreci korunarak ön yüz
  `EXPO_PUBLIC_API_URL=http://localhost:5165` ayarı ve temiz Metro cache ile yeniden
  açıldı. Başlatma logu `Waiting on http://localhost:8081` gösterdi; salt okunur
  port incelemesinde API 5165 ve ön yüz 8081 dinliyor. HTTP isteği gönderilmedi.
- API mevcut süreçte e-posta gönderimi kapalı çalışıyor. Yerel imza anahtarları
  süreç ömrüyle sınırlı; başka bir API başlangıcında aynı sırlar sağlanmalı veya
  kullanıcı yeniden giriş yapmalıdır. Bu düzeltme API'yi yeniden başlatmadı.
- Son iş feature branch push, main merge/push ve uzak SHA doğrulamasıdır.
  Kullanıcı `http://localhost:8081/register-business` sayfasını tam yenileyerek
  sonucu kontrol eder. Yeni ana adım başlatılmaz.
