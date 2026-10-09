# API v1 ve istemci uyumluluğu

2026-10-09, adım 10 geliştirme kararı. Desteklenen HTTP sözleşmesi **v1**.

## Route geçişi

- Mevcut `/api/<resource>` action'larına `/api/v1/<resource>` alias eklenir.
  İkisi aynı action, authorization, tenant, suspension ve rate-limit metadata'sını
  kullanır. Bu bir güvenlik kontrolünü kaldırma veya iki ayrı veri modeli değildir.
- Yeni cursor istemci çağrıları explicit v1 kullanır. Diğer mevcut çağrıların
  tamamı henüz taşınmadı; legacy desteği bu nedenle açık kalır.
- `/api/v2/...` ve diğer bilinmeyen sürümler başka sürüme düşmez; route yoksa 404.
  Yalnız desteklenen v1/legacy yolları `Ayarla-Api-Version: 1` alır.
  API yanıtlarında `Ayarla-Supported-Api-Versions: 1`, legacy yanıtlarında ayrıca
  `Ayarla-Legacy-Api: true` bulunur. `/api/v1evil` v1 sayılmaz.
- Convention tekrar uygulansa alias çoğalmaz. Explicit `api/v1`, `api/v2` veya
  `api/v{version}` controller'ları iç içe v1 alias almaz. Gelecek v2 controller'ı
  ayrı DTO/action ve güvenlik incelemesi gerektirir.
- `/hubs/*`, `/ops/jobs`, OpenAPI ve medya URL'lerinin otomatik sürüm geçişi yoktur.
  SignalR olayları ve oturum yenileme protokolü ayrı uyumluluk yüzeyleridir.
- Askıya alınan hesapların v1 giriş/kurtarma ve şikâyet listesi/itiraz yolları
  legacy ile eşdeğerdir; normal operasyonlara erişim açılmaz.

## Sayfa sözleşmesi

`GET /api/v1/dashboard/appointments/page`, `reviews/business/{id}/page`,
`chat/conversations/page`, `platform-admin/businesses/page`,
`platform-admin/reports/page`, `trust-center/reports/page`:

```json
{"items": [], "nextCursor": null, "hasMore": false}
```

- `pageSize`: varsayılan 30, 1–100. İstemci tek sayfada 30 kayıt gösterir.
- `cursor`: sunucunun döndürdüğü opaque değer, en fazla 512 karakter.
  Kapsam/filtre değişince eski cursor kullanılmaz. Değer bir yetki belgesi
  değildir; her sorgu yine güncel aktör/tenant/yayın yetkisiyle daraltılır.
- Sıra descending zaman + GUID; zaman alanı randevuda başlangıç, konuşmada son
  mesaj, diğerlerinde oluşturulma zamanıdır. GUID sırası SQL Server'a aittir.
- Cursor yaşayan veri üzerinde snapshot garantisi vermez. Yeni/güncellenmiş
  konuşma veya randevu sayfalar arasında yer değiştirebilir; başa dönme aksiyonu
  vardır. Son cursor yoksa `hasMore=false`; toplam sayım gerektirmez.
- Eski array endpoint'leri sessizce 30'a kırpılmaz. Büyük legacy liste borcu
  istemci geçişi sonrası kaldırılacak; eski tüketicinin tam-listesi değişmez.

## Mobil/masaüstü geriye uyumluluk politikası

1. v1 alan tipi, anlamı, route, statü kodu ve zorunlu alanlar kırılarak değişmez.
   Yeni alan nullable/optional veya güvenli varsayılanla additive olmalıdır.
2. Yeni enum değerinde istemci bilinmeyen değeri güvenle göstermeli ve geçersiz
   aksiyon sunmamalıdır; bütün eski native build'lerin bunu yaptığı varsayılmaz.
   Uyumsuz enum/alan değişimi için ayrı v2 gerekir.
3. Legacy kaldırmak için bütün desteklenen web/native tüketicileri envanterlenir,
   v1 geçişi ve kullanıcı izinli kabul tamamlanır, karar/sürüm notu/son tarih
   belgelenir. Şu anda kaldırma veya `Sunset` tarihi **yoktur**.
4. Otomatik zorunlu güncelleme, mağaza sürümü veya OTA uyumluluk kontrolü yapılmış
   değildir. Native bağımlılık değişimleri yeni native build gerektirir.
5. Authorization, tenant izolasyonu ve güvenlik hatası düzeltmeleri legacy
   sözleşmeyi zayıflatarak korunamaz. Her iki route aynı kontrolleri paylaşır.

Yerel HTTP/istemci kabulü kullanıcı yasağı nedeniyle çalıştırılmadı. Alias,
bilinmeyen sürüm, suspension ve cursor spesifikasyonları sonraki test turu içindir.
