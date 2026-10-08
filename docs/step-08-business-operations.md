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

Durum: geliştirme sürüyor; henüz tamamlanma veya davranış testi iddiası yok.
