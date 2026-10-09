# Ürün olayları: sınırlı ve kapalı sözleşme

2026-10-09: Eğitim projesinde analitik aktarımı **kapalıdır**. Collector, üçüncü
taraf SDK, endpoint, kalıcı olay deposu, log/console gönderimi veya ekranlara
otomatik instrumentasyon eklenmedi. Bu belge ve istemcideki
`services/analytics/product-event-contract.ts` gelecekte kullanılabilecek küçük
bir sözleşmeyi tanımlar; çalışan funnel/ölçüm altyapısı iddiası değildir.

## İzinli olaylar ve alanlar

Katalog: `discovery.search_completed`, `business.profile_opened`,
`booking.completed`, `queue.joined`, `chat.message_sent`. Başarılı olaylar ancak
ilgili işlem gerçekten tamamlandıktan sonra üretilebilir; butona dokunmak başarı
sayılmaz. Kod şu anda bu olayları üretmez veya göndermez.

Her payload yalnız şu beş alanı içerebilir:

- `schemaVersion`: sabit `1`.
- `event`: yukarıdaki kapalı katalog.
- `platform`: `web | android | ios`.
- `surface`: `public | customer | owner | employee | admin`.
- `outcome`: `success | failure`.

Strict runtime schema bilinmeyen alanı sessizce atmak yerine bütün payload'ı
reddeder; boyutu serbest bir `properties` nesnesi yoktur. Serbest metin ve
tanınmayan dimension değerleri kabul edilmez.

## Taşınmayacak veriler

Kullanıcı/tenant/işletme/randevu/konuşma kimliği, e-posta, telefon, isim,
yorum/mesaj gövdesi, parola/kod/token, cursor, adres/koordinat, arama metni,
ham URL/query, cihaz/oturum kimliği, kesin zaman damgası, IP veya user-agent
payload'a girmez. Hash'lenmiş kimlik de anonim sayılarak eklenmez.

Bu dar sözleşme bile future HTTP collector'ın IP/log/cookie toplamasını kendiliğinden
engellemez. Aktarım için ayrı açık kullanıcı kararı, collector veri incelemesi,
retention/sampling/boyut/rate-limit kararı, tercihler ve izinli doğrulama gerekir.
Şu anda retention **yoktur** çünkü veri tutulmaz. Mevcut güvenlik/audit logları ve
owner işletme raporları bu ürün olay sözleşmesinden bağımsızdır.

Kapalı varsayılan ve fazladan alan reddi için spesifikasyon eklendi; yerel test
çalıştırılmadı. 7. adımın atlanmış olması hukuki uygunluk iddiası değildir.
