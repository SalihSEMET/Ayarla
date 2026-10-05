# İşletme kaydı konum doğrulaması — ara düzeltme ve kurtarma kaydı

2026-10-05 tarihinde işletme kaydının `Adres doğrulanıyor` durumunda takılması
ayrı bir düzeltme paketi olarak ele alındı. Branch:
`codex/fix-business-address-verification`; başlangıç `main`: `d706848`.
Bu paket yol haritasının numaralarını değiştirmez. Sıradaki ana adım hâlâ
**4 — Bildirim güvenilirliği**; kullanıcı açıkça izin vermeden başlanmaz.

## Son durum — Windows konum servisi, 2026-10-05

İlk paket süresiz beklemeyi sonlandırdı; gerçek cihazdan koordinat alınabildiğini
kanıtlamadı. Kullanıcının Brave ve Chrome denemeleri, site ve Windows konum
izinleri açıkken yine zaman aşımına uğradı. Kullanıcı Wi-Fi kullandığını ve VPN
olmadığını belirtti.

- Salt okunur `Get-Service` ve `Win32_Service` kontrollerinde Windows konum
  servisi `lfsvc`: **Stopped / Disabled** bulundu. Wi-Fi adaptörü çalışıyordu.
- [Microsoft servis açıklaması](https://learn.microsoft.com/en-us/windows/iot/iot-enterprise/optimize/services)
  bu servis kapalıyken uygulamaların konum ve geofence alamadığını belirtir.
  Bu somut bir engeldir; tarayıcıdaki hatanın tek nedeni olduğu henüz kanıtlanmadı.
- Kullanıcı yalnız bu servisin `Manual` yapılmasına ve başlatılmasına açıkça
  izin verdi. İlk komut yönetici yetkisi olmadığı için erişim reddi aldı.
  Windows yönetici onayıyla yalnız `Set-Service -Name lfsvc -StartupType Manual`
  ve `Start-Service -Name lfsvc` çalıştırıldı; başka sistem ayarı değiştirilmedi.
- İşlem sonrasında hem `Get-Service` hem CIM sonucu **Running / Manual**.
  Web kayıt sayfası (`localhost:8081/register-business`) ve şehir API'si
  (`localhost:5165/api/locations/provinces`) HTTP 200 verdi. Sunucular test için açık.
- Bu takip paketinde uygulama kodu, veritabanı, güvenlik sınırları veya tarayıcı
  izinleri değiştirilmedi; koordinat okunmadı ve hesap oluşturulmadı.

Takip branch'i `codex/fix-web-location-acquisition`, başlangıç main'i `3755075`.
Yalnız bu kurtarma notu commit/push edilir; Windows servis değişikliği Git ile
başka bilgisayarlara uygulanmaz ve otomatik kurulumda kullanıcı onayı olmadan
konum servisi etkinleştirilmemelidir. Önceki yerel durum Stopped / Disabled idi;
geri almak da ancak kullanıcının açık isteğiyle yapılır.

Sonraki kullanıcı testinde cihaz konumu alındı ve `verify-business` isteği sunucuya
ulaştı; yeni hata adresin harita aramasında bulunamamasıydı (HTTP 400).
Bu yeni aşama [adres geocoding düzeltme notunda](business-address-geocoding-fix.md)
ele alınır; konum servisinin çalışmadığı önceki aşamayla karıştırılmamalı.
Gerçek kayıt sonucu görülmeden tüm kayıt akışı çözülmüş sayılmaz. Tam konum
günlükleri koordinat/Wi-Fi kimlikleri içerebilir; bunları paylaşma veya Git'e yazma.
Bir sonraki ana adıma geçiş izni yoktur. Servis takibinde kullanım %20, kalan %80 idi.

## Kök neden ve kanıt

- Yerel API loglarında şehir/ilçe/mahalle katalog istekleri başarılıydı; konum
  doğrulama ve Nominatim isteğine hiç ulaşılmamıştı.
- Ekran, cihaz konumu alınmadan önce `Adres doğrulanıyor` yazıyordu.
- Kurulu `expo-location` web uygulamasının izin isteği, süre sınırı olmadan
  tarayıcıdan konum alıyordu; ardından helper ikinci konum isteği yapıyordu.
  İzin penceresi veya cihaz konum sağlayıcısı yanıt vermezse akış sonlanmıyordu.
- Ayrıca API istemcisinin 15 saniyelik timer'ı HTTP başlıkları alınınca
  kaldırılıyordu. `response.text()` takılırsa süre sınırı işlemiyordu. Üç yeni
  regresyon testi eski kodda başarısız oldu; düzeltmeden sonra geçti.

## Uygulanan düzeltme

- Web tek, taze tarayıcı konum isteği kullanır: `enableHighAccuracy: true`,
  `maximumAge: 0`, `timeout: 20000`. Bağımsız 20 saniyelik uygulama timer'ı
  yanıtsız izin penceresini de sınırlar.
- Native izin isteği 15, konum isteği 20 saniyeyle sınırlanır.
- İzin reddi, bulunamayan konum, timeout, desteklenmeyen tarayıcı ve güvenli
  olmayan web bağlantısı anlaşılır mesajlarla gösterilir; yeniden deneme açılır.
- Ekran `Cihaz konumu alınıyor`, `Adres doğrulanıyor`, `İşletme oluşturuluyor`
  aşamalarını ayırır. İlk iki aşama iptal edilebilir; kayıt POST'u başladıktan
  sonra iptal sunulmaz ve eski iptal olayları da kayıt işlemini kesemez.
- Timeout, iptal, unmount ve önceki denemenin geç sonuçları kayıt başlatamaz;
  eski catch/finally yeni denemenin durumunu temizleyemez.
- Form değerleri devam eden doğrulama sırasında kilitlenir. Konum izni ve
  işletmenin bulunduğu yerde kayıt yapılması gerektiği açıklanır.
- API'nin 15 saniyelik sınırı fetch ve yanıt gövdesini birlikte kapsar;
  iptali dikkate almayan bir Promise da kullanıcı arayüzünü kilitleyemez.
- Adres controller'ı tüm sağlayıcı zincirini, rate-limit beklemesi ve yanıt
  gövdesi dahil, 12 saniyeyle sınırlar. Sağlayıcı HTTP/JSON/iptal hataları
  güvenli, tekrar denenebilir 503'e dönüşür; gerçek istemci iptali ve mevcut
  validation hataları korunur.

Adres doğrulaması atlanmadı. Cihaz mesafesi/hassasiyeti, Türkiye koordinat
kontrolleri, imzalı token'ın adres bağlaması ve geçerlilik süresi değişmedi.
Nominatim arama, cache ve rate-limit davranışı değiştirilmedi. Yeni migration,
bağımlılık veya gerçek işletme/test hesabı oluşturulmadı.

## Doğrulama ve sınırlar

- Release solution build: 0 hata, 0 uyarı.
- Normal çevrimiçi `pnpm verify`: paket uyumu, TypeScript, lint ve 38 suite içinde
  **218/218** Jest testi başarılı.
- Konum ve kayıt ekranı hedefli testleri: **28/28**; API hedefli testleri: **14/14**.
- Expo web export: **87 statik route**, işletme kayıt ekranı dahil.
- Yeni `BusinessLocationControllerTests`: Release **25/25**.
- `BusinessAddressProviderTests`: Debug **9/9**, yeni 5 regresyon dahil.
- Domain Release: **172/172**.
- Bağımsız salt okunur incelemede bu düzeltme için P1/P2 bulgu yok.

Tam backend/SQL regresyonu bu oturumda başarıyla tamamlanmadı. Windows
Application Control bazı test klasörlerindeki Domain/Infrastructure DLL'lerini
`0x800711C7` ile yükletmedi. Release Architecture çalışmasında 88 test geçti,
bir test DLL yükleme nedeniyle engellendi. Tam Infrastructure çalışmasında da
aynı engel görüldü; SQL bağlantısını vermek bunu çözmedi. Debug'ın yalnız adres
sağlayıcısı testleri başarıyla çalıştı; tüm Debug paketinin geçtiği iddia edilmez.
Windows güvenlik ayarları değiştirilmedi. Tam paketler standart CI/izinli test
ortamında yeniden doğrulanmalıdır.

Kullanıcının gerçek cihazından başarılı konum alınması ve gerçek adresin harita
sağlayıcısında bulunması otomatik testlerin garantisi değildir. İzin/Windows
konum servisi kapalıysa veya konum yeterince hassas değilse artık sonsuz bekleme
yerine açıklama gösterilir; işletme konumundayken izin verilerek tekrar denenir.

## Önemli commitler

- `2b39cd1` — `fix(client): bound response reads and propagate location cancellation`
- `1e4c551` — `fix(api): bound business address provider operations`
- `a4937c2` — `fix(client): recover business registration from stalled geolocation`

Kapanış dokümanı ve main merge'i bu commitlerden sonra kaydedilir.

## Kesinti sonrası devam

1. `git status --short --branch`; ardından `git fetch origin` ile `main` ve
   `origin/main` eşitliğini ve düzeltme branch'inin main geçmişinde olduğunu doğrula.
2. İlk paket kapanışında sunucular durdurulmuştu; kullanıcının sonraki test isteğiyle
   yeniden açıldılar ve yukarıdaki son kontrolde çalışıyorlardı. Yeniden açılacaksa
   HTTP API `localhost:5165`, web
   `localhost:8081` ve süreç ortamında `EXPO_PUBLIC_API_URL=http://localhost:5165`
   kullanılır. Development CORS bu web origin'ini kabul eder.
3. Yerel User Secrets'ta yalnız DB bağlantısı vardı. Önceki başlatmada JWT ve QR
   anahtarları yalnız süreç için üretilmişti; kapatılan süreçle sona erdiler.
   Kalıcı yerel anahtarlar gerekiyorsa README'deki User Secrets kurulumunu izle;
   gerçek anahtarları kaynak dosyasına veya Git'e yazma.
4. Her ana/düzeltme paketi ayrı `codex/` branch'inde ilerler; önemli alt işler
   İngilizce commit'lenir, tamamlanınca main'e merge/push yapılır ve durulur.
5. Limiti kontrol et; yetersizse uyarı ve kurtarma notu bırak. Bu pakette
   kapanış öncesinde kullanım %16, kalan %84 görünüyordu; maliyet garantisi değildir.
6. Sıradaki ana adıma kullanıcının açık izni olmadan geçme. İstemci kodunu
   değiştirmeden önce `apps/ayarla-client/AGENTS.md` uyarınca kesin Expo v57.0.0
   dokümanını oku.
