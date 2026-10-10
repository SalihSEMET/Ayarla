# Keşfet, marka ve geri dönüş düzenlemesi — 2026-10-10

## Kapsam ve kullanıcı izni

Branch: `codex/discovery-brand-back-navigation`.
Kullanıcı API/frontend'i kapatmayı, Ayarla markasını Keşfet bağlantısı yapmayı,
Keşfet'in çalışmasını doğrulamayı ve alt sayfalara geri dönüş eklemeyi istedi.
Bildirdiği örnek: işletme sahibi yedi günü 24 saat açık kaydetti, müşteri
erişimine geçti, fakat işletme Keşfet'te görünmedi. Bu paketteki hedefli
doğrulama izni gelecekteki kapsamlar için genel test izni sayılmaz.

## Bulunan neden

Gerçek `Ayarla` DB'sinde yalnız sayısal/status incelemesi yapıldı:
bir işletme `PendingVerification` (enum 1), yedi çalışma saati satırı 24 saat
açık. Keşfet yalnız aktif, onaylanmış ve mevcut hesap/tenant güven kurallarına
uygun işletmeleri listeler. Çalışma saati kaydetmek işletmeyi yayımlamaz.
Bu örnekte SQL araması veya müşteri erişimine geçiş kaynaklı kayıp bulunmadı.

Yayın onayı platform yöneticisinin mevcut işletme karar akışından verilir;
işletme sahibinin e-posta/MFA şartları, bağımsız kanıt ve denetim kaydı korunur.
Gerçek işletme otomatik onaylanmadı; yeni yönetici hesabı veya yetki verilmedi.
Gerçek DB, migration'lar, hesaplar, sırlar ve e-posta ayarları değiştirilmedi.

## Geliştirme

- Ortak marka `Ayarla` olarak yazılır. Web'de gerçek `href` ile Expo Link,
  native'de router navigation kullanarak `/discover` açar. Auth ekranındaki
  eski dış Link kaldırıldı; iç içe bağlantı oluşmaz.
- Ortak Geri düğmesi uygulama geçmişi varsa geri gider; yoksa sayfanın uygun
  üst ekranına `replace` eder. Ana panel sekmelerine gereksiz Geri eklenmedi.
- Giriş/kayıt/kurtarma/erişim seçimi, işletme detayı, randevu, canlı sıra,
  değerlendirme, konuşma, koleksiyon, vitrin, operasyonlar/takvim, bildirimler,
  güven merkezi, hesap güvenliği ve bulunamayan sayfa kapsamda.
- İşletme/randevu/değerlendirme yükleme ve hata durumlarında da Geri bulunur.
  MFA kurtarma kodları gösterildikten sonra eski oturumlar iptal edildiği
  için Geri güvenli çıkış/giriş akışını kullanır; iptal edilmiş oturuma dönmez.
- İşletme özetinde ve ayarlarda yayın durumu kartı, 24 saat açıklaması ve
  güven merkezi bağlantısı görünür. Keşfet boş sonuç açıklaması aynı ayrımı
  belirtir; mevcut yayın/güvenlik filtresi gevşetilmedi.
- Public Keşfet'e filtre temizleme ve sonuç yenileme eylemleri eklendi.
  Tekrar açılışta sonuçlar yeniden alınır; saat kaydı ilgili public cache'leri
  de geçersizleştirir. Panelim aktif rolün panelini açar.

## Gerçekleştirilen hedefli doğrulama

- Jest native preset: **7 suite, 41 test geçti**. Ortak marka/Geri, geçmişsiz
  bağlantı hedefleri, yayın status kartı, private favori izolasyonu, public
  filtre/sayfa reseti, detay yükleme/hata Geri, dashboard ve route izinleri.
- SQL marketplace spatial/open/filter/pagination testi: **1 geçti**.
- Yeni SQL + gerçek API pipeline testi: **1 geçti**. Aynı sahibi/müşteri rolü
  olan test hesabında 7 gün 24 saat kaydı sonrası pending işletme listelenmez;
  fixture içinde verified yapılan sentetik işletme listelenir. 13 kayıt ile
  sayfalama, metin/şehir/ilçe/kategori/puan/açık filtreleri ve eksik konumlu
  open-now isteğinin 400 cevabı doğrulandı.
- Tarayıcı kontrolü yalnız izole fixture API'si (5185) ve geçici frontend ile
  yapıldı: gerçek href/klavye ile Ayarla → Keşfet, 13 kayıt/sayfa 2, şehir +
  açık filtresinde tek sonuç, detayın yedi günü, Geri ile filtrelerin korunması,
  boş sonuç ve filtre temizleme. Konum, harita ve dış paylaşım açılmadı.
- TypeScript ve ESLint geçti. Offline web/Android/iOS export tamamlandı.
  İlk sandbox denemesinde Hermes geçici dosya yazma iznine takıldı; aynı
  offline export uygun süreç izniyle başarılı oldu. Sistem ayarı değişmedi.
- Browser screenshot'ları yerel/ignored `artifacts/runtime/` altında:
  `discovery-navigation.jpg` ve `discovery-brand-back.jpg`. Sentetik veri içerir.

Fixture'ler kendi GUID'li test DB'lerini oluşturup temizledi; e-posta, push,
arka plan çalışanları ve kalıcı anahtar dosyaları devre dışıydı. Kapanışta
`Ayarla_OwnerHttp_*` DB sayısı sıfır; gerçek işletme hâlâ pending ve yedi günü
24 saat açık. Tam test suite, gerçek cihaz, SMTP veya yük testi yapılmadı.

## Teslim / devam sınırı

Önemli İngilizce Conventional Commit'ler, branch push, normal main merge/push
ve uzak SHA doğrulaması sonrası dur. API 5165, geçici API 5185 ve frontend 8081
kapalı; son port kontrolünde dinleyici yok. Kullanıcı yeni talimat vermeden
sunucuları açma, işletmeyi onaylama veya son teslim/portföy işine geçme.
