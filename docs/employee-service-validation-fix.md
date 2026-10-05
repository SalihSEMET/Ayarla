# Çalışan hizmeti ekleme ve öneri onayı — düzeltme ve devam notu

2026-10-06. Branch: `codex/fix-employee-service-validation`.
Başlangıç main: `11fb0cb`. Bu paket kullanıcı tarafından istenen ara düzeltmedir;
sıradaki ana adım **4 — Bildirim güvenilirliği** için izin verilmiş değildir.

## Kanıtlanan neden

Doğrudan hizmet ekleme ve öneri onayında süre 30, hazırlık 15, fiyat 1000 gibi
geçerli değerler genel `The request contains invalid values.` hatasına yol açıyordu.
API logunda `RangeAttribute.SetupConversion -> DecimalConverter -> ArgumentException`
ve iç `FormatException` görüldü. Sorun girilen fiyat değil, iki DTO'nun decimal
üst sınırı `999999999.99` metninin geçerli kültürle ayrıştırılmasıydı.
Türkçe ve Almanca kültürlerinde bu metin exception üretiyor, İngilizcede çalışıyordu.
İstemcinin iki akıştaki sayısal payload alanları doğruydu.

## Düzeltme ve sınırlar

- `CreateEmployeeServiceDto` ve `ApproveEmployeeServiceDto` fiyat aralığı artık
  `ParseLimitsInInvariantCulture` ve `ConvertValueInInvariantCulture` kullanır.
  [Microsoft .NET API açıklaması](https://learn.microsoft.com/en-us/dotnet/api/system.componentmodel.dataannotations.rangeattribute.parselimitsininvariantculture?view=net-10.0)
  esas alınmıştır. Fiyat sınırı 0–999999999.99, süre 5–1440, hazırlık 0–240 korunur.
- Owner ekip ekranı ekleme/onay API alan hatalarını ilgili giriş altında gösterir;
  boş, sonlu olmayan, kesirli süre/hazırlık ve sınır dışındaki girdileri göndermez.
  Eski hata temizlenirken sürmekte olan isteğin pending/çift gönderim koruması kaybolmaz.
- Global sunucu kültürü, genel exception mesajları, API sözleşmeleri, yetkilendirme,
  tenant izolasyonu ve randevu kuralları değiştirilmedi. Migration gerekmez.
- Virgüllü para girişinin yerelleştirilmesi bu pakete dahil değildir; yol haritası
  5.3 altında bekler. Ondalık test girdileri API'de sayısal JSON değerleridir.

## Doğrulama

- Backend RED: yeni kültür sözleşmesi 110 testte 36 geçti / 74 başarısızdı;
  gerçek MVC doğrulaması aktif API'deki aynı exception zincirini üretti.
- Backend GREEN: aynı 110/110 başarılı. Her kültürde taze attribute/MVC metadata
  ile `tr-TR`, `de-DE`, `en-US`, fiyat ve süre sınırları, alan bazlı HTTP 400 sözleşmesi.
- İlk tam Release Architecture çalışması **225/225** başarılı. Bundan sonra yalnız
  mevcut yetkilendirme testine Add/Update owner-policy assertion'ları eklendi;
  son derleme başarılı fakat son Architecture tekrarını Windows Application Control
  test DLL'inde `0x800711C7` ile engelledi. Bu son tekrar başarılı sayılmadı;
  güvenlik politikası gevşetilmedi veya engel atlanmadı.
- Son Release Domain **172/172**, ilgili Infrastructure/gerçek SQL testleri
  **13/13** başarılı, atlanan test yok. SQL testleri Türkçe kültürde doğrulanmış
  ekleme ve öneri/onay sonuçlarını yeniden okuyarak 30/15/1000 ve ondalık fiyatı,
  ayrıca başka tenant erişiminin reddini kontrol eder.
- SQL testleri yalnız `Ayarla_ServiceValidation_<GUID>` gibi geçici test DB'leri
  kullandı. Bu yeni testlerin temizliği prefix + exact GUID guard ile korunur;
  gerçek `Ayarla` DB'sinde test hesabı veya hizmet oluşturulmadı.
- Client RED: 14 ilk ekran testi, 2 doğru payload testi geçti / 12 başarısızdı.
  Son yeni ekran testleri **17/17**, tam `pnpm verify` **235/235** (39 suite)
  başarılı; Expo paket uyumu, TypeScript ve lint başarılı.
- Son `pnpm export:web` başarılı (87 route). Son çözüm Release derlemesi
  `--no-incremental --warnaserror` ile 0 hata / 0 uyarı.
- Bağımsız incelemede bekleyen istek sırasında reset riski bulundu ve iki deferred
  regresyonla düzeltildi; son incelemede birleştirmeyi engelleyen bulgu kalmadı.
- API `localhost:5165` yeniden başlatıldı, ekip web sayfası `localhost:8081/owner/team`
  HTTP 200. Discovery okuması HTTP 200; yetkisiz ekleme/onay denemeleri HTTP 401.
  Gerçek kullanıcı hesabında hizmet ekleme/onay yapılmadı; kullanıcı tekrar test eder.

Tüm Infrastructure/SQL paketi yeniden çalıştırılmış değildir. Architecture son
tekrarındaki Windows policy engeli nedeniyle bütün testlerin son derlemede geçtiği
iddia edilmez. Bu sınırlama iş kuralı assertion başarısızlığıyla karıştırılmamalı.

## Commitler ve kesinti sonrası devam

- `6833184` — `fix(services): make employee service price validation culture invariant`
- `48f7aef` — `fix(client): validate employee service forms and show field errors`
- Kapanış dokümanı ve main merge/push bundan sonra kaydedilir.

1. Branch, temiz çalışma ağacı, `main` ve `origin/main` eşitliğini kontrol et.
2. Windows Application Control engelini aşma; normal CI/test koşullarında
   Architecture tekrarını doğrula. Kültür testi cache'i eski hatayı maskeleyemez.
3. API ve web test için açık bırakılır. Yeniden başlatmada kalıcı yerel anahtarlar
   varsa kullanılır, yoksa yalnız süreç içinde rastgele geliştirme anahtarı üretilir;
   sırları Git'e yazma. Eski geliştirme oturumu tekrar giriş gerektirebilir.
4. Kullanıcı hem doğrudan hizmet eklemeyi hem öneri onayını test eder. Otomatik
   sahte hesap/izole SQL testleri gerçek hesabındaki işlemin tamamlandığını kanıtlamaz.
5. Her paket ayrı `codex/` branch'inde; önemli işler İngilizce commit; tamamlanan
   paket main'e merge/push ve remote doğrulaması; ardından kullanıcı kontrolü için dur.
6. Başlangıçta limit %24 kullanılmış / %76 kalmıştı; kapanış kontrolünde %28
   kullanılmış / %72 kalmıştı. Adım maliyeti için kesin garanti verilmez.
