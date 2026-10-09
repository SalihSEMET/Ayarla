# Müşteri favorileri ve ayarlar düzenlemesi — 2026-10-09

## Kapsam

Kullanıcının iki ekran görüntüsüyle istediği ek geliştirme paketi.
Branch: `codex/customer-favorites-navigation`. Ana geliştirme/kabul aşamalarını
yeniden başlatmaz; son teslim/portföy çalışması hâlâ sonraki talimata bağlıdır.

- İşletme ayarlarındaki vitrin ve operasyon bağlantıları ayrı bir aralıklı
  gruptadır; başlıkla ve birbirleriyle bitişmez.
- `/customer/favorites` panelde Keşfet'in hemen altında ayrı sekmedir.
  Masaüstünde yan menüde, dar ekran/native'de alt menüde kalp ikonu kullanır.
- Favoriler; metin, kategori, şehir/ilçe, minimum puan, açık olma durumu,
  açık konum isteğiyle mesafe/sıralama, liste/harita ve sayfalama sunar.
  Konum otomatik alınmaz; filtreler açık uygula eylemiyle gönderilir.
  Temizleme ve favoriden çıkarma eylemleri vardır.
- `/customer/library` yalnız son görüntülenenler, kayıtlı aramalar ve uygunluk
  bildirimlerini içerir. Üstte yalnız Geri eylemi; geçmiş yoksa müşteri paneline
  dönüş vardır. Koleksiyonum bağlantısı Keşfet ve Favorilerim'de korunur.

## Veri sınırları

`GET /api/marketplace/favorites` (v1 alias'ı da mevcut konvansiyonla) Customer
policy, discovery rate limit ve no-store kullanır. Kullanıcı kimliği query'den
değil doğrulanmış oturumdan gelir. Aktif/suspend edilmemiş müşteri hesabı
serviste de doğrulanır. Favori koşulu SQL'de count ve pagination'dan önce
uygulanır; başka müşterinin favorileri/recent kayıtları sonuçlara girmez.
Keşfet'in yayın, tenant, owner, saat/istisna, spatial ve puan kuralları ortak
arama uygulamasında korunur. Public discovery özel kullanıcı filtresi almaz.

İstemci favori cache'i kullanıcı/tenant/mod/session epoch ile ayrılır. Ekleme
ve çıkarma koleksiyon/favori cache'ini geçersizleştirir; son sayfadan çıkarma
sonrası boşalmış sayfa numarası son geçerli sayfaya döner. DB migration/reset,
gerçek hesap/veri silme veya Gmail sırrı/config değişikliği yoktur.

## Doğrulama sınırı

- Release solution/test assembly derlemesi: 0 uyarı, 0 hata.
- TypeScript ve resmi Expo lint: başarılı.
- Offline web export: yeni favori route'u dahil statik çıktı.
- Regresyon taslakları: SQL'de favorite ownership/filter/paging/open/spatial/
  suspension, endpoint policy/cache, istemci özel API/cancellation/query-scope,
  filtre/çıkarma ve library geri dönüşü.
- **Bu pakette davranış testleri çalıştırılmadı.** Önceki kabul sonuçları bu
  değişikliklerin çalıştırılmış regresyon kanıtı değildir. Kullanıcı manuel
  kontrol edecek; GitHub CI sonucu ayrıca görülmeden başarı iddiası yapılmaz.

## Devam sınırı

Normal branch push ve main merge/push sonrası dur; yeni talimatı bekle.
API yeni Release sürümüyle localhost:5165'te, frontend localhost:8081'de
manuel kontrol için açık bırakılır. Süreç kimlikleri güncel runtime kaydından
doğrulanır; eski PID'leri kontrol etmeden kapatma. Son teslim düzenine geçme.
