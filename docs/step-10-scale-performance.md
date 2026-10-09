# Adım 10 — Ölçek ve performans

2026-10-08: Kullanıcı 10. adıma izin verdi. Başlangıç main `a070a7e`;
branch `codex/step-10-scale-performance`.

## Kapsam ve sınırlar

- Dashboard randevuları, public yorumlar, admin işletmeleri ve konuşma listeleri
  için sınırlı keyset/cursor sayfaları; yeni istemci bu endpoint'leri kullanır.
  Eski array endpoint'leri mobil uyumluluk için korunur; sessiz kesme yapılmaz.
- Açık işletme sorgusunu SQL'e taşı; saat dilimi, gece taşması, kapanış ve yaz
  saati sınırlarını koru. Arama ve sayfalama indekslerini ekle.
- Açık v1 route'ları, legacy geçiş ve mobil uyumluluk politikası.
- Kişisel veri toplamayan ürün olay sözleşmesi ve ölçek kabul planı.
- Eğitim/portföy projesine ücretli altyapı veya ödeme sağlayıcısı eklenmez.
  Çoklu instance yayını 7. paketin atlanan altyapısına bağlıdır; bu adımda
  yayın iddiası değil, sınırlar ve sonraki kabul senaryoları belgelenir.
- Yerel davranış/yük/HTTP/UI/SMTP testleri çalıştırılmaz. Statik build, tip/lint,
  EF model ve SQL metadata incelemesi izinlidir. Sunucular kapalı kalır.
- Gerçek hesaplar korunur; additive migration öncesi yedek alınır. Sırlar yok.
- İngilizce commit'ler; paket sonunda branch/main push ve uzak SHA doğrulaması.

Başlangıç limit okuması %53 kullanılmış / %47 kalan; iş maliyeti garantisi değildir.

## Durum

- [x] Cursor API'leri ve istemci listeleri; scope değişiminde kalıcı sayfa sıfırlama.
- [x] SQL discovery ve indeks migration'ları; yedek sonrası gerçek DB'ye uygulandı.
- [x] v1 alias/uyumluluk kodu ve politika; bilinmeyen sürüm yanlış v1 header'ı almaz.
- [x] Kapalı, strict allowlist ürün olay sözleşmesi; harici aktarım/collector yok.
- [x] Tek-instance eğitim sınırları, ertelenmiş yük/bağlantı kabul planı ve ödeme kararı.
- [x] Statik kontroller, yedek/migration, geliştirme teslim kaydı.
- [ ] Kullanıcı izniyle davranış/bağlantı/yük kabulü (bu geliştirme turunda yasak).

## Tamamlanan geliştirme

2026-10-08'de ara verilen paket, kullanıcının 2026-10-09 izniyle aynı branch'te
tamamlandı. `[x]` geliştirme teslimidir; davranış veya ölçülmüş performans kabulü
değildir. Yerel testler çalıştırılmadı; API/frontend açılmadı.

### İnceleme düzeltmeleri

- v1 convention idempotent; future v2/version route'larına nested alias üretmez.
- Cursor error sonrası eski özel veriler gizlenir; A → B → A filtre geçişinde eski
  sayfa geri gelmez. Tek sayfalık arayüz, scope/cancellation ve mevcut mutation
  prefix invalidation korunur.
- Moderasyon sayfası en fazla üç bounded hedef batch'i kullanır; non-admin listede
  private evidence yüklenmez. Mevcut archived karar/itiraz görünürlüğü korunur;
  rapor cursor indeksleri bu nedenle unfiltered'dır.
- SQL TVF gece/24 saat/merged-window, half-open kapanış ve DST sınırlarını modeller.
  Skipped DST sınırı discovery'de fail-closed; booking strict domain kuralı değişmez.
  CREATE FUNCTION nested EXEC ile transaction/idempotent script batch'inde geçerli;
  computed collation yalnız bir kez üretilir. Full-text kurulmadı.

### Şema ve veri koruma

Yerel `localhost\SQLEXPRESS` / `Ayarla` için SQL Server varsayılan yedek dizininde
`Ayarla_before_scale_20261009_1022.bak` COPY_ONLY/CHECKSUM yedeği başarıyla alındı.
Restore tatbikatı yapılmadı. Sonrasında üç migration uygulandı:

- `20261008111435_AddScaleQueryIndexes`
- `20261009100431_AddModerationCursorIndexes`
- `20261009101811_AlignModerationCursorIndexCoverage`

İlk iki migration sonrasında üçüncü, uygulanmış geçmişi değiştirmeden yalnız üç
moderasyon indeksinin filtresini kaldırır. Kullanıcı satırı silmez. Önce/sonra
hesap sayısı **2**, işletme sayısı **1** olarak korundu. Metadata: ops inline TVF,
2 persisted Turkish computed sütun, 12 etkin indeks ve son migration kaydı mevcut;
moderasyon indeksleri unfiltered, diğer yeni indeksler filtered. Gmail ayarları
ve gerçek hesaplar değiştirilmedi. Rollback, yeni discovery kodunu eski şemayla
bırakmamalı; incelenmiş roll-forward/yedek kurtarması tercih edilir.

### Final statik kontroller

Release solution (test assembly'leri dahil): **0 uyarı / 0 hata**. TypeScript,
ESLint sıfır uyarı sınırı, EF pending-model ve web/Android/iOS offline export
başarılı. Export'taki NO_COLOR/FORCE_COLOR yalnız terminal renk ortamı uyarısıdır.
Native export native cihaz/build kabulü değildir. Final idempotent SQL kaydı
ignored `artifacts/step-10-migration.sql` altında üretildi ve batch/DDL incelendi.

Cursor codec/lookahead/SQL GUID sırası, moderation evidence/archived karar,
normal/gece/24 saat/kapanış/DST/Turkish SQL discovery, v1 alias/suspension,
client scope/error ve analytics strict schema spesifikasyonları hazırdır.
**Hiçbiri yerelde çalıştırılmadı**; fixture DB/HTTP/UI/SMTP/yük trafiği yoktur.
GitHub otomatik CI değiştirilmedi; uzak CI başarısı iddia edilmez.

Politika ve sonraki kabul: [API uyumluluğu](api-compatibility.md),
[ürün olayları](product-analytics-contract.md), [ölçek kabul planı](scale-acceptance-plan.md).
Geliştirme commit'leri feature/main'e normal merge ile teslim edilir; kesin uzak
SHA son teslim mesajıyla doğrulanır. Sonraki işlem yalnız kullanıcı talimatıyla
toplu test/hata düzeltmedir. [Güncel devam notu](step-10-resume.md).
