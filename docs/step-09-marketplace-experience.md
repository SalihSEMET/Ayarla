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

- Yayın/ücretli kaynak yok: medya bu eğitim projesinde yerel sağlayıcıda saklanır;
  CDN hesabı açılmaz. Medya doğrulama, boyut/kota ve tenant/yayın sınırı korunur.
- Harita isteğe bağlı yüklenir; cihaz konumu harita sağlayıcısına otomatik
  gönderilmez. Yol tarifi kullanıcı aksiyonuyla harita uygulamasını açar.
- Şube gereksinimi bildirilmedi: organization/branch modeli ve veri taşıma bu
  eğitim hedefinde gerekli değil. Mevcut tenant=işletme varsayımı korunur.
  Gelecekte gerekirse organization üyeliği, branch->tenant eşlemesi, owner portal
  seçimi, geriye uyumlu migration/backfill ve ayrı kabul çalışması gerekir.
- Test spesifikasyonları eklenebilir fakat kullanıcı izin verene kadar çalıştırılmaz.

Durum: geliştirme sürüyor; test kabulü ve main teslimi henüz yapılmadı.
