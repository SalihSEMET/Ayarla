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
- [ ] 5.4 Kontrast, seçim erişilebilirliği, bilinçli review, klavye ve responsive navigasyon.
- [ ] 5.5 QR manuel giriş build sınırı ve ayarlara yönlendirme.

## Doğrulama

5.1–5.3: TypeScript, ESLint ve solution derlemesi başarılı (0 uyarı/hata).
Yerel davranış testi yok. Expo SDK 57 dokümantasyonu ve
WCAG 2.2 kontrast ölçütleri geliştirmede referans alınır; canlı UI erişilebilirlik
uyumluluğu test edilmeden sertifika/garanti iddiası yapılmaz.
