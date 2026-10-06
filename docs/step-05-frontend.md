# Adım 5 — Ön yüz doğruluk ve erişilebilirlik

2026-10-06. Başlangıç main: `7d6af1b`.
Branch: `codex/step-05-frontend-correctness-accessibility`.

Kullanıcı yalnız 5. ana adıma izin verdi. Adım 6 izinsiz başlamaz. Önemli
paketler İngilizce conventional commit ile kaydedilir; adım sonunda main'e
merge/push, remote kontrolü ve durma kuralı geçerlidir.

Yerel Jest/dotnet test/verify, manuel HTTP/UI/cihaz senaryosu çalıştırılmaz;
GitHub otomatik CI açık kalır. Derleme/typecheck/lint statik geliştirme
kontrolüdür, davranış doğrulaması değildir. Sunucular kapalı tutulur.
QR fiziksel bulunma/replay denemeleri kullanıcı kararıyla toplu test aşamasına
ertelenir. Test kodu CI için geliştirilebilir; yerelde çalıştırılmaz.

Başlangıç limit göstergesi %33 kullanılmış / %67 kalmış; kesin maliyet
garantisi değildir. Yetersiz olursa checkpoint bırakılır ve kullanıcı uyarılır.

- [x] 5.1 Keşif filtreleri, hizmet aksiyonları, yenileniyor bilgisi.
- [x] 5.2 Sohbet ad/önizleme/unread, eski mesaj sayfalama ve sanallaştırma.
- [x] 5.3 İşletme saat dilimi, gerçek tarih/saat seçici, Türkçe para parser'ı, adres iptali.
- [x] 5.4 Kontrast, seçim erişilebilirliği, bilinçli review, klavye ve responsive navigasyon.
- [x] 5.5 QR manuel giriş build sınırı ve ayarlara yönlendirme.

## Teslim edilen geliştirmeler

- Konum olmadan `openNow` hem UI hem istek üretiminde kapalıdır; nedeni
  açıklanır. Arama metni backend'in desteklediği işletme/kategori/mahalle
  alanlarını anlatır. Önceki sonuçların yenilendiği görünürdür; eski sayfa
  verisi üzerinden sayfalama kapalıdır. Queue açık hizmetlerde randevu ve
  canlı sıra ayrı aksiyonlardır.
- Owner/employee konuşmalarında müşteri adı, en fazla 160 karakterlik son
  mesaj ve kişiye/tenant'a bağlı unread sayısı vardır. `beforeUtc` ve
  `beforeMessageId` aynı zamana ait mesajların SQL sırası üzerinden ilerler.
  Eski dört parametreli servis sözleşmesi korunur. Mesaj ekranı ters FlatList
  ile en son mesajda açılır, eski sayfaları isteğe bağlı yükler. SignalR/REST
  cache'i sayfalar arasında dedup yapar; eski mesaj tekrarını yeni mesaj
  gibi göstermez. Okundu işareti yalnız odaklanmış, foreground konuşmada
  gönderilir. Eski uyumluluk cache'i 100 mesajla sınırlıdır.
- İşletme saat dilimi randevu, personel profili, sıra, sohbet, mesai, reminder
  ve inbox DTO'larına taşınır. Personel gün/range başlangıçları işletme
  takviminden türetilir; sunucu UTC instant'ları UI'da açık saat dilimiyle
  biçimlenir. Tarih etiketleri date-only olduğu için başka saat dilimine
  çevrilmez. Eski payload uyumluluğu için fallback `Europe/Istanbul`dir.
- Web HTML date/time, native Expo UI community datetime picker kullanır.
  Takvim doğrulaması gerçek gün/ay/artık yılı kontrol eder; saatler 00:00–23:59
  ile sınırlıdır. Geceyi aşan işletme çalışma saati mevcut domain kuralına
  uygun olarak korunur. Para parser'ı `1.000,50`, `1000,50` ve `1000.50`
  kabul eder; negatif, scientific notation ve belirsiz biçimleri reddeder.
  `1.000` Türkçe binlik gruplama olarak 1000'dir.
- Adres katalog zincirinde AbortController, güncel istek kimliği ve unmount
  koruması vardır; geç gelen eski ilçe/mahalle sonucu seçimleri değiştiremez.
- Semantik warning/danger/muted/primary ve dark wordmark renkleri okunabilir
  çiftlerle güncellenir. Klavye focus-visible halkası ve seçili/busy/disabled
  durumları vardır. Yorum puanı null başlar; bilinçli yıldız seçimi gerekir.
  iOS KeyboardAvoidingView, keyboard tap/dismiss davranışı ve tab safe-area
  ayrımı eklenir; Android sistem resize davranışı korunur. Mobil ikonlu tab,
  1024px ve üstü webde 220px sol navigasyon kullanılır. Yeni bağımlılık yoktur.
- QR manuel giriş `__DEV__` veya yalnız internal EAS profilinin boolean
  build bayrağıyla görünür. Production profili flag'i zorla kapalı üretir.
  Native kamera reddinde ayarlar aksiyonu, webde site izni açıklaması vardır;
  eşzamanlı scan callback'leri tek mutasyonla sınırlanır. Bu bir UI/build
  sınırıdır, cihaz attestation'ı veya fiziksel bulunma kanıtı değildir.
  Backend'in tenant/süre/tek kullanımlık token kontrolleri korunur.

## CI için eklenen kod (yerelde çalıştırılmadı)

- Gerçek tarih/saat, Türkçe para ve uzak saat dilimi date-only regresyonları.
- Light/dark semantik kontrast çiftleri ve seçili/busy buton erişilebilirliği.
- Puanın boş başlaması, konumsuz filtre ve çift hizmet aksiyonu ekranları.
- Chat cache replay/dedup ve eski sayfa/cursor korunması.
- SQL Server aynı timestamp cursor, tenant/recipient unread ve preview sınırı.
- Adres kataloğunda AbortSignal aktarımı ve QR build politikası.
- Mevcut servis ekranı mock'ları ve chat API cursor beklentileri güncellendi.

## Doğrulama

5.1–5.5: TypeScript, ESLint ve solution derlemesi başarılı (0 uyarı/hata).
Yerel davranış testi yok. Expo SDK 57 dokümantasyonu ve
WCAG 2.2 kontrast ölçütleri geliştirmede referans alınır; canlı UI erişilebilirlik
uyumluluğu test edilmeden sertifika/garanti iddiası yapılmaz.

Renk geliştirmesindeki statik sRGB hesaplaması: warning/light-soft 6,35:1,
danger/light-soft 5,68:1, muted/light-surfaceMuted 6,12:1; primary-soft çifti
de 4,5:1 altına düşmeyecek şekilde koyulaştırıldı. Bunlar tasarım hesabıdır,
gerçek ekran/ekran okuyucu test sonucu değildir.

Fiziksel QR/replay, kamera izinleri, iOS/Android klavye, responsive görünüm,
ekran okuyucu sırası ve uçtan uca işletme saat dilimi senaryoları toplu test
aşamasına ertelendi. CI otomatik çalışır; sonucu okunmadan başarılı olduğu
iddia edilmez. Sunucular bu adımda başlatılmadı; DB/entity değişmediği için
yeni migration gerekmedi. Limit ara kontrolde %35 kullanılmış / %65 kalmış.

## Commit ve devam kaydı

- `69a6625` — `feat(frontend): improve discovery actions and paginated chat timelines`
- `d8c368b` — `feat(frontend): localize business dates and currency inputs`
- `6089961` — `feat(client): improve accessibility and gate manual attendance`

Adım 5'in geliştirme kapsamı tamamlandı; `main`e merge/push ve uzak commit
eşitliği teslimde kontrol edilir. Sıradaki ana adım **6 — Kimlik, işletme güveni
ve moderasyon**; kullanıcının yeni izni olmadan başlanmaz. Test yasağı devam eder.

Kaynaklar: [Expo SDK 57](https://docs.expo.dev/versions/v57.0.0/),
[Expo UI](https://docs.expo.dev/versions/v57.0.0/sdk/ui/),
[Camera](https://docs.expo.dev/versions/v57.0.0/sdk/camera/),
[WCAG 2.2 contrast](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html).
DateTimePicker sürüm ayrıntıları kurulu `@expo/ui` 57.0.21 primary type/source
üzerinden de incelendi; web implementasyonu native stub yerine HTML picker'dır.
