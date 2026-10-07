# Owner veri erişimi ve web konsol düzeltmesi — 2026-10-07

## Kapsam ve kullanıcı izni

Kullanıcı owner ekranlarının verileri alamadığını gösteren sekiz ekran görüntüsü
ve konsol çıktısı paylaştı; sunucuların kapatılmasını, nedenlerin giderilmesini,
**yalnız bu isteğe özel testlerin çalıştırılmasını**, kurallara uygun main teslimini
ve sunucuların tekrar açılmasını istedi. Bu izin sonraki ana adımların test yasağını
kaldırmaz. 7. adım başlamadı. Gmail gönderimi kapalı kalır.

Branch: `codex/fix-owner-data-tenant-context`.

## Neden ve düzeltme

- JWT `OnTokenValidated` olayı, doğrulanmış principal henüz `HttpContext.User`
  üzerine yerleşmeden request-scoped `AppDbContext` oluşturuyordu. Context'in
  değişmez `TenantId` snapshot'ı null kalıyordu; owner rolü geçerli olsa bile profil,
  rapor, randevu, sıra ve mesai servisleri 403 dönüyordu. Ekip filtresi boş liste
  döndürebiliyordu. SignalR'ın çalışması bu REST context sorununu gizliyordu.
- Oturum/kullanıcı/rol doğrulaması ayrı ve dispose edilen bir DI scope'a taşındı.
  Asıl request context kimlik doğrulamadan sonra gerçek tenant ile oluşturulur.
  Tenant filtreleri, üyelik, session family/revision ve yetki kontrolleri korunur.
- Native SVG `accessible=false` web DOM'una aktarılmaz; dekoratif ikonların
  `aria-hidden` özelliği korunur.
- Web screen-layout sınırı odak kaybeden sayfanın DOM odağını React snapshot
  aşamasında, `aria-hidden` mutation'ından önce bırakır. React'in commit sonrasında
  eski odağı geri yüklemesine karşı layout aşamasında tekrar kontrol edilir.
  Görünür ekran içi güncellemeler ve dışarıdaki sekme odağı bozulmaz. Native
  navigation davranışı değiştirilmez. Gizli ekranın erişilebilirlik koruması kaldırılmaz.
- Performans sorgusu hatası artık boş içerik olarak gizlenmez; açıklama ve tekrar
  deneme gösterilir.
- API config native/stub window üzerinde olmayan `location` alanını okumaz.
  Babel runtime açık bağımlılık yapıldı; web test preset'i ve eski test mock/handler
  beklentileri mevcut SDK/kod sözleşmesine hizalandı. Framework sürümleri yükseltilmedi.

## Çalıştırılan doğrulamalar

- Düzeltmeden önce gerçek login + JWT + SQL HTTP testinde aynı
  `/api/business/profile` 403 / `A tenant context is required` hatası yeniden üretildi.
- Son backend koşusu: **276/276 başarılı**. Bunun 4'ü gerçek API pipeline'ı ve
  benzersiz `Ayarla_OwnerHttp_<guid>` SQL veritabanlarıyla yapılan regresyonlardır;
  kalan 272'si mevcut architecture/authorization/API sözleşme testleridir.
- Sekiz endpoint: profil, çalışanlar, genel istatistik, performans, randevular,
  staff sıra, mesai QR ve mesai raporu. İki owner arasında ardışık sorgular, gerçek
  dolu randevu/fiyat/gelir alanları, tenant filtreleri ve başka tenant'ın çalışanına
  404 doğrulandı. Eksik token 401; customer/yetkisiz veya eksik tenant 403;
  süresi dolmuş token, iptal edilmiş family ve değişmiş security revision 401.
- İlgili istemci koşusu: **89/89 başarılı, 14 suite**. API, session/cache/assurance,
  owner team/dashboard, sıra paneli ve chat/QR realtime senaryoları.
- Web DOM koşusu: **4/4 başarılı**. Tüm gerçek web SVG ikonları, snapshot mutation
  sırası, ekran dışı odağın korunması ve gerçek SDK 57 navigator'ında push/back.
- TypeScript ve kaynak/config ESLint: başarılı. `git diff --check`: başarılı.
- Test host'larında SMTP/push/background worker kapalı, data protection geçici.
  Test DB temizliği yalnız sabit prefix + tam GUID doğrulamasından sonra yapılır.
  Fixture kurulum hatalarında da cleanup çalışır; ilk kurulum denemelerinden kalan
  dört sentetik DB tam ad/zaman kontrolünden sonra silindi. Son metaveri sorgusu:
  kalan `Ayarla_OwnerHttp_<guid>` DB sayısı 0.
  Gerçek `Ayarla` verileri ve kullanıcı hesapları değiştirilmedi.
- HTTP SQL regresyonları CI SQL job'ına; web DOM koşusu client test/verify komutuna
  eklendi. GitHub CI sonucu ayrı değerlendirilir; yerel başarı uzak CI başarısı demek değildir.

Bu sonuçlar bildirilen kapsamı doğrular; tüm projenin hatasız veya üretime hazır
olduğunu iddia etmez. Fiziksel tarayıcıda kullanıcı kabul kontrolü hâlâ gereklidir.

## Teslim ve devam noktası

Önemli işler İngilizce Conventional Commit'lerle kaydedilir. Branch push,
non-force main merge/push ve uzak SHA eşitliği son teslimde kontrol edilir.
Kendi belge commit'inin SHA'sını bu dosyaya tekrar yazmak için yeni commit döngüsü
oluşturma; güncel SHA için `git log` ve uzak main referansını oku.

API Release/http 5165, web localhost 8081 ve açık
`EXPO_PUBLIC_API_URL=http://localhost:5165` ile kullanıcı kontrolüne açılır.
`AccountEmail__DeliveryEnabled=false` korunur. Process-only JWT/QR anahtarları
yenilendiğinden kullanıcı sert yenileme yapıp gerekirse tekrar giriş yapmalıdır.
Bu ara düzeltme tamamlanınca dur; yeni ana adıma kullanıcı izni olmadan geçme.
