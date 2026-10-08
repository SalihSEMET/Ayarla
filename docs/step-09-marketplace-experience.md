# Adım 9 — Marketplace ve görsel ürün deneyimi

2026-10-08: Kullanıcı 9. adıma izin verdi. Başlangıç main `ab4c299`;
branch `codex/step-09-marketplace-experience`. 7. paket atlandı; eğitim/portföy
kapsamı korunur. 10. adıma ayrıca izin olmadan geçilmez.

## Çalışma sınırları

- API/frontend kapalı kalır. Yerel davranış testi, HTTP/UI/device/SMTP testi,
  test DB ve gerçek e-posta yok. Build, tip/lint, EF model ve SQL incelemesi izinli.
- Önemli parçalar ayrı İngilizce Conventional Commit; bitince branch/main push,
  uzak SHA doğrulaması ve durma. Tamamlanmamış paket main'e tamamlandı denmez.
- Gerçek hesaplar korunur. Migration öncesi yedek; DB reset yok. Sırlar commit edilmez.
- Başlangıç limit okuması %39 kullanılmış / %61 kalan; kalan yüzde iş garantisi değildir.

## Alt paketler

1. Anonim keşif ve paylaşılabilir işletme sayfası; güvenli yerel dönüş hedefiyle
   rezervasyon/mesaj/sıra anında giriş veya müşteri portalı seçimi.
2. Kontrollü kategori kataloğu, geriye uyumlu kategori dönüşümü, Türkçe arama,
   puan/şehir/ilçe/mesafe/sıralama filtreleri.
3. Açıklama/iletişim/olanaklar, çalışan biyografisi ve hizmet açıklaması;
   logo/kapak/galeri/çalışan fotoğrafı için sınırlı, yetkili yükleme.
4. Harita/yol tarifi; hesap kapsamlı favoriler, son görüntülenenler ve kayıtlı
   aramalar; yeniden rezervasyon ve tek seferlik uygunluk bildirimli bekleme listesi.
5. Şube kararını kaydet, migration/statik kontroller ve teslim kaydını tamamla.

## Ürün kararları

- Yayın/ücretli kaynak yok: medya bu eğitim projesinde `MarketplaceMedia` SQL
  tablosunda sınırlı binary olarak saklanır; CDN hesabı açılmaz. Bu bilinçli eğitim
  kararıdır: DB yedeği görselleri de kapsar; büyük üretim ölçeğinde object storage
  adaptörü, içerik taraması ve erişim/önbellek politikası ayrı paket gerektirir.
- Harita isteğe bağlı yüklenir; cihaz konumu harita sağlayıcısına otomatik
  gönderilmez. Yol tarifi kullanıcı aksiyonuyla harita uygulamasını açar.
- Şube gereksinimi bildirilmedi: organization/branch modeli ve veri taşıma bu
  eğitim hedefinde gerekli değil. Mevcut tenant=işletme varsayımı korunur.
  Gelecekte gerekirse organization üyeliği, branch->tenant eşlemesi, owner portal
  seçimi, geriye uyumlu migration/backfill ve ayrı kabul çalışması gerekir.
- Test spesifikasyonları eklenebilir fakat kullanıcı izin verene kadar çalıştırılmaz.

## Geliştirilen paket

- `/discover` ve `/business/[businessId]` auth gate dışındadır. Randevu/sıra
  hedefi yalnız dar yerel route allowlist'inden geçerek giriş/kayıt ve müşteri
  erişim seçimi sonrasında korunur. İşletme mesajı için girişten sonra profil
  sayfasına dönülür; ziyaretçinin bilgisi dışında mesaj oluşturulmaz.
- Sekiz sabit kategori ve beş olanak kataloğu; yeni işletmede kategori ID'si
  zorunlu. Bilinen eski kategori etiketleri additive backfill ile eşlenir;
  bilinmeyenler `other` olur, özgün etiketleri silinmez. Sahip düzenleyince
  etiket katalogla eşitlenir. UI'da şehir/ilçe, kategori, minimum puan, 5–100 km
  mesafe, sıralama ve açık filtresi vardır. Cihaz konumu açık aksiyonla, süre
  sınırı ve unmount/oturum iptaliyle alınır; kişisel koleksiyona kaydedilmez.
- Türkçe case/accent karşılaştırması sabit `Turkish_100_CI_AI` SQL collation'ıyla
  yapılır. Kategori/şehir/ilçe/puan birleşik indeksi eklendi. Full-text motoru
  kurulmadı: 10. pakette ölçümle SQL full-text katalog/indeksi ve dil/tokenizer
  kararı verilir; mevcut arama DTO'su korunarak sağlayıcı değiştirilebilir.
  `openNow` mevcut saat değerlendiricisini ve işletme özel kapanışlarını kullanır;
  adayların bellekte değerlendirilmesinin ölçeklendirilmesi 10. pakete aittir.
- Owner Ayarlar -> “Vitrin, görseller ve hizmet açıklamaları”
  (`/owner/marketplace`) ile kategori, açıklama, telefon, HTTPS web/Instagram,
  olanaklar, personel biyografisi ve hizmet açıklamalarını düzenler. Owner/tenant
  sınırı DB'den her işlemde yeniden doğrulanır. Çalışana yalnız ek permission
  vermek vitrin düzenleme hakkı sağlamaz.
- JPEG/PNG dosya başına 2 MiB, 4096 piksel/12 MP giriş sınırı; çıktı en fazla
  1600 piksel JPEG. SkiaSharp ile yeni raster/encoder oluşturularak EXIF/GPS/XMP
  taşınmaz, EXIF yönü uygulanır, şeffaf arka plan beyaza birleşir. Logo/kapak/
  personel fotoğrafı değiştirilir; galeri en fazla altı, işletme toplamı 32 MiB.
  Silme aksiyonu açık onay ister. MIME, byte boyutu ve tür kapsamı kısıtlıdır;
  yükleme rate-limited'dir. Oturum/tenant fotoğraf seçilirken değişirse yükleme
  başlamaz. Public medya yalnız doğrulanmış aktif işletme/aktif personelde 200
  döner; diğer durumda 404. Serbest legacy görsel URL'leri otomatik embed edilmez.
- Harita liste üzerindeki seçili işletmenin pinini gösterir; çoklu pin/cluster
  değildir. İsteğe bağlı OSM embed + attribution kullanılır; yalnız işletmenin
  yayımlanmış koordinatı sağlayıcıya gider. Yol tarifi açık aksiyonla harita
  uygulamasını açar. Web paylaşımı destek varsa share sheet, aksi halde panodur.
- Müşteri Hesabım/Keşfet -> `/customer/library`: aktif yayındaki en fazla 100
  favori, son 30 görüntüleme, en fazla 20 adlandırılmış arama. Hesap/portal/tenant/
  epoch kapsamlı query'ler, API sınırı ve mutasyon invalidation kullanılır.
  Şehir olmadan açık filtresi ve cihaz koordinatı/mesafeye sıralama kayıtlı
  aramaya taşınmaz. Yayından kaldırılmış işletme listelenmez.
- Randevularım'dan aynı hizmetle yeniden rezervasyon; uygun saati olmayan bir
  gün için en fazla 20 aktif bekleme isteği. İstek bugün–90 gün aralığındadır.
  Aynı müşteri/hizmet/gün tekrar isteği mevcut waiting kaydına döner. Ortak slot
  hesaplama kullanılır; ayrı uygunluk modeli yaratılmaz. Hangfire dakikalık job
  boş saat görünce rowversion + transaction + idempotent outbox ile bir kez
  bildirim kuyruğuna alır. Randevu kategori tercihi ve mevcut inbox/SignalR/Expo
  push kanalları kullanılır; yeni e-posta kanalı eklenmez. İstek gün sonunda
  biter, müşteri kendi isteğini kaldırabilir. Bildirim **yer ayırmaz** ve saatin
  hâlâ boş olduğunu garanti etmez. Mevcut slot/çakışma/QR/sıra kuralları korunur;
  pasif tenant'a eski doğrudan rezervasyon bağlantısıyla erişim de engellenir.
- Yeni özel ekranlar mevcut `(owner)`/`(customer)` rol kapılarının altındadır;
  yalnız anonim keşif ve paylaşılabilir profil bu kapılar dışında tutulur.

## Şema ve kurtarma

`20261008104047_AddMarketplaceExperience`, gerçek yerel `localhost\SQLEXPRESS` /
`Ayarla` DB'sine uygulandı. Öncesinde SQL Server varsayılan yedek dizininde
`Ayarla_before_marketplace_20261008_1045.bak` COPY_ONLY/CHECKSUM yedeği alındı.
Yedek alma başarıyla tamamlandı; restore tatbikatı yapılmadı. Önce/sonra hesap
sayısı 2, işletme sayısı 1 olarak aynı kaldı. Dört yeni tablo ve profil alanları
eklendi; geçersiz kategori veya devre dışı/untrusted yeni check constraint sayısı
0 okundu. Bu SQL metadata kontrolüdür, uygulama davranış testi değildir.

Yeni vitrin/koleksiyon/medya verisi varken `Down` sessiz veri kaybı yerine hata
verir. Roll-forward veya incelenmiş/doğrulanmış yedek kurtarması gerekir.

## Statik doğrulama ve sonraki oturum

Release solution (test assembly'leri dahil) derlemesi 0 uyarı/0 hata; TypeScript,
sıfır uyarı sınırında ESLint, EF model/migration uyumu, web/Android/iOS export
derlemeleri başarılıdır. `NO_COLOR`/`FORCE_COLOR` çıktısı terminal renk ortamı
uyarısıdır, uygulama derleme hatası değildir. Son kaynaklar için aynı kontroller
teslimden önce yenilenir. Build/export çalışması davranış kabulü değildir.

Domain katalog, medya boyut/re-encode/URL, SQL tenant/owner/müşteri koleksiyonu/
bekleme sınırı ve istemci güvenli dönüş hedefi spesifikasyonları eklendi.
Değişen kategori/açık filtre erişilebilirlik sözleşmeleri güncellendi. Bunların
**hiçbiri yerelde çalıştırılmadı**; test DB, HTTP/UI/cihaz/SMTP testi veya gerçek
e-posta yok. GitHub mevcut otomatik CI ayarı değiştirilmedi; sonucu görülmeden
uzak test başarısı iddia edilmez.

Mobil development build `expo-image-picker`/`react-native-webview` native
modülleri ve fotoğraf izin açıklaması için yeniden oluşturulmalıdır. Mikrofon
izni eklenmez; mevcut QR kamera izni korunur. Gerçek picker, EXIF yönleri,
galeri silme/değiştirme, OSM embed, paylaşım/pano, dar ekran, oturum değişimi,
eşzamanlı slot boşalması/iptal, bildirim tercihi ve outbox kurtarma davranışları
ana adımlar sonunda kullanıcı izniyle ayrıca denenmelidir.

9. paket geliştirme teslimidir; davranış kabulü ertelenmiştir. 7. paket hâlâ
atlanmıştır. API/frontend kapalı kalır. Sonraki aday **10 — Ölçek, performans ve
ürün büyümesi**dir; kullanıcı izin vermeden başlanmaz. Kapanış kontrolünde limit
%50 kullanılmış / %50 kalan, ordinary usage allowed=true; yetersizlik görünmedi.
Kesin main teslim SHA'sı uzak referans ve son teslim mesajıyla doğrulanır.
