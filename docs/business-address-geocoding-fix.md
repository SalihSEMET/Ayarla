# İşletme adresinin harita araması — düzeltme ve devam notu

2026-10-05. Branch: `codex/fix-business-address-geocoding`.
Başlangıç main: `a659d4e`. Bu paket bir ara düzeltmedir; sıradaki ana adım
**4 — Bildirim güvenilirliği** için kullanıcı izni yoktur.

## Kanıtlanan sorun

Windows `lfsvc` servisi kullanıcı onayıyla etkinleştirildikten sonra kullanıcı
cihaz konumunun alındığını doğruladı. Sonraki hata `verify-business` HTTP 400 ve
adresin haritada bulunamamasıydı; cihaz konumu zaman aşımıyla karıştırılmamalı.

Mevcut geocoder her adayda mahalle adına zorunlu `Mahallesi` ekliyordu.
Kullanıcının açık onayıyla yalnız mahalle/şehir düzeyinde iki Nominatim sorgusu
yapıldı: ekli biçim 0 sonuç, yalın mahalle adı 1 doğru bölge sonucu verdi.
Bina, kat, daire ve cihaz koordinatları bu kontrolde gönderilmedi; gerçek
adres ayrıntıları testlere veya bu nota yazılmadı. İlk canlı kontrol girişimi
açık paylaşım izni olmadığından otomatik güvenlik denetimi tarafından engellendi;
kontrol ancak kullanıcı bu veri ve hedef için açık izin verdikten sonra yapıldı.

Arama ayrıca kat/daire talimatlarını ilk sorguya katıyor, genel merkez ilçe
etiketini harita adının parçası kabul ediyor ve numaralı sokak yazımlarını
eşdeğer biçime getirmiyordu. Boş harita yanıtı adresin yanlış olduğunu kanıtlamaz.

## Kapsam ve güvenlik

- Yalnız arama metni düzenlenir; kaydedilen adres ve token'ın bağlandığı
  özgün adres alanları değiştirilmez. Kat/daire detayları haritaya gönderilmez.
- Mahalle eki sadeleştirilir, numaralı sokakların sınırlı yazım çeşitleri
  düzenlenir; gerçek ilçe isimleri korunur, genel `Merkez` arama metninden çıkarılır.
- En fazla üç arama adayı ve aday başına küçük bir sonuç kümesi kullanılır.
  Dönüşün ülke/bölge bağlamı, sokak bağlamı ve sonlu/geçerli koordinatları denetlenir.
- Önceden var olan mahalle merkezi fallback'i yaklaşık konumdur; bina/kapı
  numarasının haritada doğrulandığı iddia edilmez. İlçe/şehir merkezi veya cihaz
  koordinatı adres eşleşmesi olarak kullanılmaz.
- Cihaz hassasiyeti, Türkiye sınırı, cihaz-adres mesafesi ve token'ın süre/alan
  bağlaması korunur. Harita eşleşmesi yoksa kayıt doğrulamasız ilerlemez.
- Sağlayıcı istekleri, önbellek, iptal ve endpoint süre sınırı korunur.
  Başarısız HTTP istekleri de saniyede bir istek sınırını tüketir.
- Varsayılan sağlayıcı değişmez. Nominatim uyumlu başka bir HTTPS endpoint'e
  yazılım güncellemeden geçebilmek için `BusinessLocationVerification:GeocoderBaseUrl`
  yapılandırması eklenir; ortam değişkeni biçimi
  `BusinessLocationVerification__GeocoderBaseUrl` olur. URL credentials/query/fragment
  içeremez ve `/` ile bitmelidir. İstemci bu URL'yi belirleyemez.

[Nominatim arama belgesi](https://nominatim.org/release-docs/latest/api/Search/)
ve [kullanım/gizlilik koşulları](https://operations.osmfoundation.org/policies/nominatim/)
esas alınmıştır: otomatik tamamlama veya toplu alan taraması yoktur; bu uygulama
genel amaçlı harita arama servisi değildir. Kullanıcı tarafından başlatılan
adres doğrulaması sınırlı ve önbellekli kalmalıdır.

## Doğrulama

- Eski uygulamada yeni provider regresyonlarının ilk 30'u çalıştırıldı:
  19 assertion başarısız, 11 başarılı; sorunlar koddan bağımsız varsayılmadı.
- Son Release çözüm derlemesi: 0 hata, 0 uyarı (`--no-incremental --warnaserror`).
- Son Release adres provider testleri: **50/50** başarılı, test atlanmadı.
- Son Release tüm Architecture paketi: **115/115** başarılı; konum doğrulama,
  sağlayıcı controller'ı ve yeni URL yapılandırması kontrolleri dahil.
- Normal çevrimiçi `pnpm verify`: paket uyumu, TypeScript, lint ve **218/218**
  Jest testi (38 suite) başarılı. Bu pakette istemci kaynak kodu değişmedi.
- Bağımsız son kod incelemesinde engelleyici bulgu kalmadı.
- Yeni Release API mevcut yerel SQL veritabanıyla yeniden başlatıldı. Kayıt web
  sayfası, şehir listesi ve işletme discovery okuması HTTP 200; API CORS origin'i
  `http://localhost:8081`. Kişisel veri içermeyen boş `verify-business` isteği
  model doğrulamasında HTTP 400 ile reddedildi. `lfsvc` hâlâ Running / Manual.
  Gerçek işletme kaydı yapılmadı; kullanıcının tekrar denemesi bekleniyor.

Tam solution/SQL regresyonu geçtiği iddia edilmez. Ek Domain Release denemesinde
Windows Application Control test DLL'ini `0x800711C7` ile yükletmedi ve test keşfi
yapılamadı. Provider testlerinin Debug denemesinde de Application DLL'i engellendi;
aynı testlerin son Release çalışması başarılıdır. Windows güvenlik politikaları
değiştirilmedi. Bu paket için tüm SQL entegrasyon paketi yeniden çalıştırılmadı;
veritabanı şeması veya kayıt servisi değişmedi, yeni migration yoktur.

## Önemli commitler

- `579a3a3` — `test(location): preserve business address verification safeguards`
- `b256086` — `fix(location): normalize Turkish address searches and validate map matches`
- `c83eda4` — `feat(api): configure the address geocoder endpoint safely`

Kapanış dokümanı ve main aktarımı bu commitlerden sonra kaydedilir.

## Kesinti sonrası devam

1. Branch, çalışma ağacı ve `main`/`origin/main` eşitliğini kontrol et.
2. İlgili provider ve doğrulama testlerinin son sonuçlarını kontrol et;
   Windows Application Control engelini assertion başarısızlığıyla karıştırma.
   Güvenlik politikasını gevşetme veya DLL engelini atlama.
3. API `localhost:5165`, web `localhost:8081`; çalışma sonunda test için açık bırakılır.
   API tekrar başlatılacaksa kalıcı yerel sırlar varsa kullan, yoksa yalnız süreç
   içinde geliştirme anahtarları oluştur; gerçek sırları Git'e yazma.
4. Servis değişikliği Git ile başka Windows bilgisayarlarına uygulanmaz.
   `lfsvc` etkinleştirmeyi otomatik kurulum adımı yapma; açık kullanıcı izni gerekir.
5. Gerçek kayıt sonucunu kullanıcı test eder. Canlı mahalle araması ve sahte HTTP
   regresyonları, kullanıcının gerçek bina/işletme kaydının tamamlandığını kanıtlamaz.
6. Önemli işler İngilizce commit'lenir; tamamlanan paket main'e merge/push edilir.
   Kullanıcının kontrolü ve yeni adım izni beklenir. Başlangıçta limit %21 kullanılmış,
   %79 kalmıştı; kapanış kontrolünde %24 kullanılmış, %76 kalmıştı.
   Kesin maliyet garantisi değildir.
