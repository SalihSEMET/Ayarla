# Adım 8 — İşletme operasyon deneyimi

## Yetki, kapsam ve doğrulama sınırı

2026-10-08: Kullanıcı projenin eğitim/portföy projesi olduğunu, halka
açılmayacağını belirtti; 7. paketi atlayıp 8. pakete izin verdi. KVKK, hosting,
ücretli kaynak veya gerçek yayın bu paketin kapsamı değildir. Temel güvenlik ve
tenant sınırları korunur. API/frontend kapatıldı. Önceki e-posta manuel
kontrolleri kullanıcı beyanıyla başarılı; yeni işin test sonucu sayılmaz.

Branch: `codex/step-08-business-operations`. Önemli parçalar İngilizce Conventional
Commit'lerle kaydedilir. Paket bitmeden main'e tamamlandı diye teslim edilmez;
kapanışta branch/main push ve uzak SHA kontrolünden sonra durulur. 9. adıma geçilmez.

Yerel davranış testi, HTTP/UI senaryosu, SMTP/test e-postası veya test DB yok.
Derleme, tip/lint, kaynak/migration incelemesi ve EF model kontrolü izinli.
Regresyon spesifikasyonları eklenebilir; çalıştırılmadıkları açıkça kaydedilir.
GitHub otomatik CI değiştirilmez; sonucu görülmeden başarılı sayılmaz.

## Uygulama sırası

1. Haftalık şablon: çalışan/gün/saat aralığı, tarih aralığına atomik uygulama,
   hafta kopyalama ve toplu program düzenleme. Çakışmada sessiz üzerine yazma yok.
2. Mola/izin/özel kapanış: aynı uygunluk istisnasını hem slot hem sıra kullanır;
   mevcut aktif randevuyu sessiz iptal eden veya geçersizleştiren işlem yok.
3. Gün/hafta takvimi: işletmenin saat dilimi, çalışan/durum filtresi, detay ve
   mevcut yaşam döngüsü aksiyonları; dar ve geniş ekran yerleşimleri.
4. Kontrollü taşıma + manuel kayıt: aynı müşteri/işletme/çalışan kilit sırası ve
   uygunluk denetimi, reminder/outbox tutarlılığı, audit ve kişisel ICS paylaşımı.
5. Personel izinleri: mevcut rızaya dayalı çalışan üyeliği üzerine dar yetkiler;
   owner yönetimi, anlık DB yetki kontrolü, tenant/portal erişim sınırı.

## Başlangıç

- Main başlangıcı: `5d98348` (e-posta düzeltmesi).
- Çalışma ağacı temizdi. Hesaplar/veriler korunur; DB reset yapılmaz.
- Başlangıç limit göstergesi %23 kullanılmış / %77 kalan. Bu bir maliyet
  garantisi değildir; limit yaklaşırsa kullanıcı uyarılır ve devam kaydı bırakılır.
- İstemci talimatı ve Expo v57.0.0 referansı kaynak değişikliğinden önce okundu:
  https://docs.expo.dev/versions/v57.0.0/.

## Geliştirilen paket

- Haftalık çok aralıklı şablon; tarih aralığına atomik uygulama, pazartesi başlayan
  hafta kopyalama ve mevcut programı açık onayla toplu değiştirme. Aktif randevu
  ve hazırlık süresini mesai dışında bırakacak değişiklik reddedilir.
- Çalışan molası/izni ve tüm işletme için özel kapanış/tatil. Aynı UTC aralıkları
  slot üretimi, sıra kabulü ve sıra yaşam döngüsünde kullanılır. Aktif randevu
  veya sıra ile çakışan yeni kapanış sessiz iptal yapmaz; 409 ile reddedilir.
- İşletmenin saat diliminde gün/hafta takvimi; çalışan/durum filtreleri, geniş
  ekranda sütunlar, dar ekranda gün seçimi, detay modalı ve mevcut yaşam döngüsü
  aksiyonları. Pasif çalışan/hizmete ait geçmiş kayıtlar tenant sınırıyla korunur.
- Aynı çalışan/hizmette müşteri ve yetkili personel taşıması; rowversion,
  request ID replay/payload kontrolü, müşteri -> işletme -> çalışan kilit sırası,
  müşteri çakışmaları, eski reminder bastırma, yeni schedule revision ve audit.
  Onaylı randevunun müşteri tarafından taşınması yeniden onay gerektirir;
  personel taşıması mevcut durumu ve kayıtlı fiyatı korur.
- Owner/resepsiyon için kayıtlı müşteri e-postasıyla atomik onaylı manuel randevu.
  İsimsiz misafir/sahte kullanıcı üretilmez; gelecekteki uygun slot seçilir.
- Kişisel ICS dışa aktarımı: webde dosya indirme, Android/iOS'ta geçici dosya
  paylaşımı. UTC, kararlı UID, artan revizyon, TEXT kaçışları ve UTF-8 satır katlama.
  E-posta, not, cihaz konumu veya token dosyaya yazılmaz. Mobil development build
  yeni native `expo-sharing` modülü için yeniden oluşturulmalıdır; cihazda
  paylaşım davranışı henüz denenmedi.
- Çalışan üyeliği üzerinde DB'den her işlemde okunan permission maskesi:
  takvim görüntüleme 1, takvim yönetimi 2, program yönetimi 4, finans 8.
  Resepsiyon=3, takvim yöneticisi=7, finans görüntüleyici=8; owner=15.
  Takvim yönetimi görüntüleme iznini de gerektirir. Yeni personelde ek yetki yok;
  yalnız owner yetki verebilir. Çalışanın mevcut kendi-randevu erişimi korunur.
  Delegasyon üzerinden diğer çalışanların fiyatına erişmek ayrıca finans izni
  ister. Finans özeti müşteri verisi içermeyen tamamlanan randevu fiyat toplamıdır;
  tahsilat/ödeme ürünü değildir.
- Mevcut tenant/portal seçim ve önbellek izolasyonu yeniden kullanıldı. Yeni
  sorgular oturum/tenant/epoch kapsamlıdır; mutasyon ve inbox bildirimleri ilgili
  takvim/program/slot verilerini geçersizleştirir.

### Ekran girişleri

- Owner: Ayarlar -> “Takvim, çalışma programı ve personel yetkileri”
  (`/owner/operations`; bildirim hedefi `/owner/calendar`).
- Çalışan: Hesabım -> “İşletme operasyonları ve yetkilerim”
  (`/employee/operations`). Yetkisiz paneller açılmaz; mevcut erişim seçiciyle
  işletme değiştirilebilir.
- Müşteri: Randevularım -> uygun kayıtta taşıma ve ICS; iptal/değerlendirme korunur.

## Şema ve kurtarma kaydı

`20261008083403_AddBusinessOperations`, gerçek yerel `localhost\SQLEXPRESS` /
`Ayarla` geliştirme DB'sine uygulandı. Dört yeni tablo, personel permission alanı,
taşıma request alanı ve reminder snapshot/revision eklendi. Eski reminder
snapshot'ları mevcut randevudan dolduruldu; boş snapshot sayısı **0** okundu.
Hesaplar/veriler sıfırlanmadı. Öncesinde SQL Server'ın varsayılan yedek dizininde
`Ayarla_before_business_operations_20261008_94ac9e8e.bak` COPY_ONLY/CHECKSUM yedeği
başarıyla alındı. Restore tatbikatı yapılmadı. Operasyon verisi oluştuğunda `Down`
veri silmek yerine hata verir; incelenmiş roll-forward veya doğrulanmış yedek gerekir.

## Doğrulama sınırı ve sonraki oturum

Release solution derlemesi 0 uyarı/0 hata; TypeScript, sıfır uyarı sınırıyla lint,
EF model/migration uyumu ve web/Android/iOS export derlemeleri başarılı.
Bunlar davranış testi veya fiziksel cihazda çalışma sonucu değildir.
Domain, SQL tenant/izin/slot/taşıma ve istemci sözleşme/tarih regresyon
spesifikasyonları eklendi, **yerelde çalıştırılmadı**. Test DB oluşturulmadı;
HTTP/UI/SMTP testi ve gerçek e-posta gönderimi yapılmadı. CI değiştirilmedi;
uzak test sonuçları görülmeden başarı iddiası yoktur.

Kullanıcı ana adımların sonunda izin verdiğinde özellikle eşzamanlı taşıma/rezervasyon,
yetki iptali ve tenant değişimi, reminder yarışları, toplu mesai rollback'i,
istisna sırasında sıra kapanışı, DST günleri, mobil modal/ICS paylaşımı ve dar
ekran akışları birlikte denenmelidir.

7. paket eğitim/portföy kararıyla **atlandı**, tamamlandı sayılmaz. 8. paket
geliştirme teslimidir; davranış kabulü ertelenmiştir. API/frontend kapalı tutulur.
Sonraki aday 9. Marketplace ve görsel ürün deneyimi; **kullanıcı izni olmadan başlama**.
Kapanış öncesi limit okuması %34 kullanılmış / %66 kalan; limit yetersizliği yoktu.
