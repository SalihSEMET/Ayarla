# Ayrıntılı yerel demo veritabanı — 2026-10-11

## Talimat ve kapsam

Kullanıcı bütün proje veritabanının sıfırlanmasını, 5'i Giresun'da ve
Ankara/İstanbul/İzmir'de birer tane olmak üzere 8 ayrıntılı işletme eklenmesini,
sonrasında API/frontend'in manuel kontrol için açılmasını istedi. 2026-10-10'da
görseller ve `codex/development-showcase-dataset` branch'i hazırlanırken iş
kullanıcı tarafından durduruldu. O gün DB silinmedi ve demo kayıtları eklenmedi.
Kullanıcı 2026-10-11'de kalan işlerin tamamlanmasını istedi.

Bu sıfırlama yetkisi yalnız proje DB'si **Ayarla** için kullanıldı. SQL instance
üzerindeki diğer DB'ler ve `master` silinmedi. Gmail/User Secrets değiştirilmedi.
Genel davranış testleri veya gerçek e-posta/SMTP/cihaz/yük testleri çalıştırılmadı.

## Yedek ve temiz kurulum

- Windows authentication ile `localhost\SQLEXPRESS`, instance `MrDark\SQLEXPRESS`
  ve `Ayarla` ONLINE/MULTI_USER durumu kontrol edildi.
- Silme öncesi COPY_ONLY/CHECKSUM yedeği:
  `C:\Program Files\Microsoft SQL Server\MSSQL17.SQLEXPRESS\MSSQL\Backup\Ayarla_before_showcase_20261011_58811497ACCD4F639B695683FB2AD9D2.bak`.
- `RESTORE VERIFYONLY ... WITH CHECKSUM` başarılı; msdb kaydında copy-only,
  checksum ve dosya yolu doğrulandı. Gerçek geri yükleme provası yapılmadı.
- Beklenen instance ve yeni yedek tekrar kontrol edilerek yalnız `[Ayarla]`
  SINGLE_USER/ROLLBACK IMMEDIATE ile DROP edildi. Eski tüm uygulama verileri
  silindi; yukarıdaki yedekten kurtarılabilir. Kullanıcı istemeden geri yükleme yapma.
- Açık Development/yerel demo onayıyla konsol araç mevcut **24 migration'ı**
  baştan uyguladı. Son migration:
  `20261009101811_AlignModerationCursorIndexCoverage`.

## Demo içeriği

[Seeder kataloğu ve kullanım](../tools/Ayarla.DemoSeeder/README.md) sekiz işletmeyi,
konumları, çalışma düzenini ve tekrar kurulum sınırlarını açıklar. İşletmeler,
kişiler, adres detayları ve fiyatlar tamamen kurgusaldır. Yaklaşık koordinatlar
gerçek doğrulanmış işyeri adresi değildir. Yerel fixture işletmeler `Verified`
olarak yaratıldı; uygulamanın normal onay/yayın güvenlik kuralları değiştirilmedi.

Kurulum sonrası salt-okunur sayımlar:

| Kayıt | Sayı |
| --- | ---: |
| İşletme / aktif yayın koşullarını sağlayan işletme | 8 / 8 |
| Giresun / Ankara / İstanbul / İzmir | 5 / 1 / 1 / 1 |
| Kullanıcı / çalışan | 89 / 32 |
| Onaylı çalışan-hizmet ilişkisi | 96 |
| İşletme açılış günü | 56 |
| Medya: 16 fotoğraf + 8 logo + 32 baş harf rozeti | 56 |
| Haftalık şablon / tarihli çalışma aralığı | 32 / 4.704 |
| Randevu / randevuya bağlı yorum | 160 / 64 |
| AccountEmailOutbox / NotificationOutbox (API açılmadan önce) | 0 / 0 |

Tarihler 2026-10-11 Europe/Istanbul gününe göre üretildi. Çalışma aralıkları
önceki 35 günden sonraki 60 güne kadar uzanır; öğle arası ve kişisel izinler
eklendi. Hizmetlere fiyat, süre ve hazırlık arası; ekibe biyografi ve yetki
dağılımı eklendi. Randevular çalışanın vardiyasına uyar, müşteri rezervasyonları
çakışmaz. Randevu durumları domain geçişleriyle oluşturuldu; yorumlar tamamlanan
ziyaretlere bağlıdır ve puan özetleri bunlardan türetildi. Mesajlar, favoriler,
son görüntülenenler, mesai kayıtları ve berber/pet sıra politikaları da vardır.

Gerçek e-posta ve push gönderilmedi. Seed'in oluşturduğu uygulama içi bildirim
geçmişi korunurken gönderim kuyruğu aynı transaction içinde temizlendi.
Sonradan kullanıcı işlemleri ve normal API worker'ları DB sayılarını değiştirebilir.

## Giriş ve kontroller

Parola Git'e veya bu belgeye yazılmadı. CSPRNG ile üretilmiş ortak yerel demo
parolası ve 89 hesap `artifacts/runtime/demo-accounts.md` içinde; ID/sayı manifest'i
`artifacts/runtime/demo-dataset.json` içinde. İkisi Git-ignored. Genel müşteri:
`musteri@ayarla.test`. İşletme sahipleri ve çalışanlarda müşteri rolü de bulunur.
Eski tarayıcı oturumu silinmiş hesaplara ait olabilir: çıkış veya gizli pencere kullan.
Bu `.test` fixture hesaplar gerçek e-posta teslimini denemek için uygun değildir.

Seeder ve API Release derlemesi başarılı. Seeder restore'unda NuGet güvenlik
verisi kaynağına erişilemediği için **NU1900** uyarısı kaldı; yeni paket eklenmedi,
audit güvenlik ayarları kapatılmadı. Bu yüzden bağımlılık audit başarısı iddia edilmez.
API derlemesi 0 uyarı/0 hata. Katalog/transaction tutarlılık ve SQL metadata
kontrolleri başarılı; bunlar kapsamlı davranış testi değildir.

16 fotoğraf önceki gün built-in imagegen ile üretildi; projenin
`tools/Ayarla.DemoSeeder/assets` klasörüne kopyalandı. [Prompt seti](../tools/Ayarla.DemoSeeder/assets/prompts.md)
ve dosya eşleştirmesi kayıtlıdır. Kod-native logolar ve çalışan baş harf rozetleri
gerçek insan portresi olarak sunulmaz.

## Teslim durumu

İngilizce Conventional Commit, branch push ve normal main merge/push ile teslim.
Son teslim mesajında uzak main SHA'sı doğrulanır. API hedefi `http://localhost:5165`,
frontend `http://localhost:8081`; kullanıcının manuel kontrolü için açık bırakılır.
Açılış sonuçları doğrulanmadan bu belge tek başına sunucuların açık olduğunun
kanıtı sayılmaz. Sonraki talimat gelene kadar yeni ana adıma/son teslim paketine geçme.
