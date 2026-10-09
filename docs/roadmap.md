# Ayarla Uygulama Yol Haritası

Bu belge, mevcut teknik ve ürün denetiminde bulunan sorunları küçük, bağımsız,
test edilebilir çalışma paketlerine ayırır. Amaç büyük bir yeniden yazım yapmak
değil; çalışan çekirdeği koruyarak Ayarla'yı sırayla güvenli, doğru, operasyonel
ve sonrasında büyümeye hazır hale getirmektir.

## Çalışma ilkeleri

- 2026-10-08 ürün kararı: proje yalnız eğitim ve yazılım kariyeri/portföy amacıyla
  geliştiriliyor; halka açılmayacak. Kullanıcı **7. adımın tamamını atladı** ve
  doğrudan **8. İşletme operasyon deneyimi** geliştirmesine izin verdi. Bu karar
  temel güvenlik, tenant izolasyonu ve sırların korunması kurallarını kaldırmaz.
  Yayın/üretim veya hukuki uygunluk iddiası yapılmaz. Yerel test yasağı sürer;
  önceki e-posta hata prompt'una özel izin bu adıma taşınmaz.

- Her numaralı alt paket tek başına tamamlanabilir ve doğrulanabilir olmalıdır.
- Bir pakette yalnız o paketin kapsamındaki kod, test, migration ve doküman değişir.
- Davranış değişikliğinden önce veya aynı değişiklik içinde regression testi eklenir.
- Veritabanı migration'ları özellik paketlerinden ayrılmaz, fakat başka özelliklerle
  aynı migration'a karıştırılmaz.
- 2026-10-06 kullanıcı kararı: ana adımlar tamamlanana kadar yerel testler ve
  test içeren `verify` komutu çalıştırılmaz. Toplu testler kullanıcının sonraki
  talimatıyla yapılır; GitHub CI testleri bu kısıtlamanın dışındadır.
- Geliştirme sırasında derleme/statik kontroller test sonucu olarak sunulmaz;
  tamamlanan kod ile çalıştırılmamış test doğrulaması ayrı kaydedilir.
- Kritik paket tamamlanmadan ona bağımlı sonraki pakete geçilmez.
- Sırlar, gerçek kullanıcı verileri ve üretim anahtarları repoya yazılmaz.
- Tamamlanan maddeler `[x]`, sıradaki aktif madde `[~]`, bekleyenler `[ ]` olarak
  işaretlenir.

Ana sıra:

`Güvenlik ağı -> Oturum -> Randevu -> Canlı sıra -> Bildirim -> Ön yüz doğruluğu -> Kimlik ve güven -> Beta altyapısı -> İşletme deneyimi -> Marketplace -> Ölçek`

## 0. Güvenlik ağı ve geliştirme temeli

Amaç: Riskli iş kurallarını değiştirmeden önce test ve hata gözlemleme temelini
güvenilir hale getirmek.

### 0.1 — Mevcut durum doğrulaması

- [x] Backend restore/build/test sonuçlarını kaydet.
- [x] İstemci kurulum, typecheck, lint ve Jest sonuçlarını kaydet.
- [x] Atlanan SQL Server testlerini ve mevcut uyarıları ayrı listele.
- [x] Başlangıç commit'i ile çalışma ağacının temiz olduğunu doğrula.

Tamamlanma ölçütü: Mevcut hatalar ile yeni değişikliklerin oluşturduğu hatalar
birbirinden ayrılabiliyor olmalı.

### 0.2 — İstemci CI

- [x] GitHub Actions'a Node/pnpm kurulumu ekle.
- [x] Lockfile ile deterministik kurulum çalıştır.
- [x] `pnpm verify` ve gerekiyorsa web export kontrolü ekle.
- [x] CI hatasında backend job'undan bağımsız, anlaşılır çıktı üret.

Tamamlanma ölçütü: TypeScript, lint veya Jest hatası PR'ı kırmalı.

### 0.3 — Gerçek SQL Server testleri CI

- [x] CI job'una geçici SQL Server servisi ekle.
- [x] `AYARLA_TEST_SQLSERVER` değerini yalnız CI ortamında oluştur.
- [x] Tenant, booking, queue, QR, chat, reminder ve migration testlerinin
  atlanmadığını doğrula.
- [x] Test veritabanlarının başarısız koşulda da temizlendiğini doğrula.

Tamamlanma ölçütü: Kritik entegrasyon testleri standart CI'da gerçekten çalışmalı.

### 0.4 — Bağımlılık güvenliği

- [x] Genel `NU1903` bastırmasını kaldır.
- [x] NuGet ve pnpm güvenlik taramalarını çalıştır.
- [x] Bulunan paketleri güncelle veya CVE'ye özel, süreli istisna kaydet.
- [x] Dependabot/Renovate ve temel secret scanning yapılandırmasını ekle.

Tamamlanma ölçütü: Yüksek önem dereceli güvenlik uyarısı sessizce gizlenmemeli.

### 0.5 — Merkezi API hata sözleşmesi

- [x] Merkezi exception handler ve `ProblemDetails` sözleşmesi ekle.
- [x] 400, 401, 403, 404, 409, 429 ve 500 eşlemesini tanımla.
- [x] Dahili `Exception.Message` değerlerini istemciye göndermeyi kaldır.
- [x] Correlation ID üret ve loglara ekle.
- [x] İstemcinin alan bazlı validation hatalarını gösterebilmesini sağla.

Tamamlanma ölçütü: Aynı hata türü bütün controller'larda aynı HTTP statüsü ve
kararlı hata koduyla dönmeli.

## 1. Oturum ve istemci veri izolasyonu

Amaç: Aynı cihazdaki kullanıcılar ve tenant'lar arasında hiçbir eski verinin
gösterilmemesi; geçici ağ sorunlarının kullanıcıyı oturumdan atmaması.

### 1.1 — Oturuma bağlı query key yapısı

- [x] Merkezi query-key factory oluştur.
- [x] Hassas anahtarlara `userId`, `tenantId` veya session epoch ekle.
- [x] Owner, employee, customer, chat, reminder ve queue sorgularını geçir.

### 1.2 — Oturum geçişinde cache temizliği

- [x] Çıkıştan önce eski oturumun çalışan sorgularını iptal et.
- [x] Giriş, çıkış ve tenant değişiminde ilgili cache'i kaldır.
- [x] Eski in-flight isteğin yeni oturum cache'ini doldurmasını engelle.
- [x] A kullanıcısı -> çıkış -> B kullanıcısı senaryosu için test ekle.
- [x] Tenant A -> Tenant B geçişi için test ekle.

Tamamlanma ölçütü: Önceki kullanıcı veya tenant verisi bir kare dahi
gösterilmemeli.

### 1.3 — Tek refresh koordinatörü

- [x] REST ve SignalR yenilemesini aynı single-flight mekanizmasına bağla.
- [x] Token rotation sonucunu atomik olarak store'a yaz.
- [x] Yalnız kesin 400/401 invalid-token sonucunda credential sil.
- [x] Timeout, offline, 429 ve 5xx durumlarında token'ı koru ve kontrollü retry yap.
- [x] Eşzamanlı REST 401 + SignalR reconnect testi ekle.

### 1.4 — SignalR yeniden bağlanma

- [x] İlk `start()` hatası için iptal edilebilir retry döngüsü ekle.
- [x] Jitter ve üst sınırlı exponential backoff kullan.
- [x] Ağ geri geldiğinde bağlantıları yeniden başlat.
- [x] Retry tükendiğinde kullanıcıya/telemetriye görünür durum üret.

## 2. Randevu yaşam döngüsü ve doğruluğu

Amaç: Yanlış `NoShow`, çakışan rezervasyon, erken tamamlama ve onaysız reminder
gibi veri bütünlüğü problemlerini kapatmak.

### 2.1 — Acil NoShow düzeltmesi

- [x] Geçici güvenli kural olarak otomatik `NoShow` değerlendirmesini
  `EndAtUtc + grace` sonrasına taşı.
- [x] Uzun hizmetin devam ederken `NoShow` olmadığını test et.

`EndAtUtc + grace` kuralı tamamlanan durum modelinin kalıcı otomatik `NoShow`
sınırıdır.

### 2.2 — Check-in ve hizmet durumları

- [x] `CheckedIn` ve `InProgress` durumlarını domain modeline ekle.
- [x] İzin verilen geçiş tablosunu tanımla.
- [x] Migration ve mevcut veri dönüşümünü oluştur.
- [x] Owner/employee API aksiyonlarını ekle.
- [x] İstemciye check-in, hizmete başla ve tamamla kontrollerini ekle.

### 2.3 — Zamansal geçiş kuralları

- [x] Gelecekteki randevunun tamamlanmasını/no-show yapılmasını engelle.
- [x] Müşteri iptal cutoff'unu tanımla.
- [x] İptal, red ve no-show nedeni ekle.
- [x] Değişikliği yapan aktör ve zamanı durum geçmişinde sakla.

### 2.4 — Uygunluk bütünlüğü

- [x] Slotları işletme çalışma saatleriyle kesiştir.
- [x] Aynı müşterinin çakışan aktif randevusunu engelle.
- [x] Çalışan programı overlap yarışını transaction/lock ile kapat.
- [x] Çalışan veya hizmet pasifleştirilirken gelecekteki randevuları koru,
  transfer et veya kontrollü iptal et.

### 2.5 — Pending randevu süresi

- [x] İşletmenin onaylaması için SLA/son tarih tanımla.
- [x] Süresi geçen `Pending` randevuları otomatik expire/cancel et.
- [x] `Pending` randevuya yaklaşan randevu reminder'ı gönderme.
- [x] Müşteriye onay/red/expiry sonucunu bildir.

### 2.6 — Booking idempotency ve yorum güveni

- [x] Rezervasyon oluşturmaya idempotency key ekle.
- [x] Aynı anahtarla retry sonucunda aynı randevuyu döndür.
- [x] Owner/employee'nin kendi tenant'ı için müşteri yorumu üretmesini engelle.
- [x] Şüpheli durum değişikliklerini audit event olarak kaydet.

## 3. Canlı sıra yaşam döngüsü

Amaç: Kapalı işletmeye sıraya girilmesini ve çağrılan bir müşterinin akışı
kilitlemesini engellemek.

### 3.1 — Sıraya katılma doğrulaması

- [x] İşletmenin açık olduğunu kontrol et.
- [x] Çalışanın aktif programda olduğunu kontrol et.
- [x] Queue policy'nin gün/periyot penceresini açıkça modelle.
- [x] Availability ve Join endpoint'lerinin aynı kuralı kullanmasını sağla.

### 3.2 — Eksik sıra aksiyonları

- [x] `Tekrar çağır`, `Atla/Gelmedi`, `Sıraya geri koy` aksiyonlarını ekle.
- [x] Called durumundaki kayıt için timeout tanımla.
- [x] Müşteri ve personel yetkilerini ayrı ayrı doğrula.

### 3.3 — Gün sonu expiry

- [x] `QueueEntry.Expire` domain metodunu ekle.
- [x] Hangfire gün sonu/periyot sonu job'u ekle.
- [x] Eski `Waiting` ve `Called` kayıtlarını terminal duruma geçir.
- [x] Müşteri geçmişinde süresi geçmiş kaydı doğru etiketle.

### 3.4 — Sıra ekranı ve testleri

- [x] Personel UI'ına yeni aksiyonları ekle.
- [x] Bekleme tahminini mevcut servis ilerlemesine göre iyileştir.
- [x] Kapalı saat, timeout, eşzamanlı call-next ve expiry testleri ekle.

Uygulanan kurallar, migration ve doğrulama kaydı [canlı sıra belgesinde](queue-lifecycle.md),
kesinti sonrası devam noktası [Adım 4 kurtarma notunda](step-04-resume.md) bulunur.

## 4. Bildirim güvenilirliği

Amaç: Aynı olayın iki kez gösterilmemesi ve önemli işletme olaylarının kaybolmaması.

### 4.1 — Hızlı istemci düzeltmeleri

- [x] SignalR + push reminder için idempotency-key deduplication ekle.
- [x] Yerel notification verisine hedef `url` ekle.
- [x] Push kayıt hatasını görünür yap ve ağ geri geldiğinde tekrar dene.
- [x] Expo token değişimini dinle ve backend kaydını yenile.

### 4.2 — Genel notification inbox

- [x] Appointment reminder'a özel liste yerine genel notification entity tasarla.
- [x] Okundu/okunmadı, tür, hedef URL, aktör ve oluşma zamanını sakla.
- [x] Kullanıcı bazlı sayfalama ve unread count endpoint'leri ekle.

### 4.3 — Transactional outbox

- [x] Domain olaylarını transaction içinde outbox'a yaz.
- [x] Appointment, queue ve chat üreticilerini sırayla geçir.
- [x] SignalR, Expo ve gelecekteki e-posta/SMS kanallarını ayır.
- [x] Kanal bazlı attempt, retry ve son hata durumunu sakla.

### 4.4 — Expo receipt worker

- [x] Push ticket ID'lerini sakla.
- [x] Receipt'leri gecikmeli job ile sorgula.
- [x] `DeviceNotRegistered` token'larını pasifleştir.
- [x] Geçici hatalara exponential backoff uygula.
- [x] Gerçek teslim durumunu reminder kaydından ayrı tut.

### 4.5 — Olay kapsamı ve UI

- [x] Yeni randevuyu owner/employee'ye bildir.
- [x] Onay, red, iptal, reschedule ve no-show sonucunu müşteriye bildir.
- [x] Queue çağrısını kalıcı inbox'a yaz.
- [x] Offline chat push, unread badge ve bildirim tercihlerini ekle.

2026-10-06 geliştirme tamamlandı. `[x]` kodun tamamlanmasını gösterir; yerel test
doğrulaması kullanıcı kararıyla ertelendi. Inbox migration'ı yerel SQL Server'a
uygulandı. Receipt sağlayıcı kabulünü takip eder, fiziksel cihaz teslimini
kanıtlamaz. Reschedule için kalıcı zaman değişimi üreticisi hazırdır; yeni bir
rezervasyon değiştirme API/UI akışı bu bildirim paketinde eklenmedi. Ayrıntılar:
[bildirim geliştirme ve devam notu](notification-reliability.md).

## 5. Ön yüz doğruluk ve erişilebilirlik paketi

Amaç: Büyük ekran yenilemesine başlamadan önce mevcut arayüzdeki somut davranış
ve erişilebilirlik hatalarını küçük düzeltmelerle kapatmak.

### 5.1 — Keşif ve hizmet aksiyonları

- [x] Konumsuz `openNow` isteğinin 400 üretmesini engelle.
- [x] Şehir/ilçe seçimini filtre UI'ına ekle veya butonu açıklamalı devre dışı bırak.
- [x] Queue açıkken `Randevu al` ve `Canlı sıraya katıl` seçeneklerini birlikte göster.
- [x] Önceki sonuçlar gösterilirken yenileniyor durumunu belirt.

### 5.2 — Sohbet doğruluğu

- [x] Owner/employee listesinde müşteri adını göster.
- [x] Son mesaj önizlemesi ve unread sayısı ekle.
- [x] `beforeUtc` ile eski mesajları yükle.
- [x] Listeyi sanallaştır ve ilk açılışta son mesaja konumlan.

### 5.3 — Tarih, saat ve para

- [x] DTO/UI boyunca işletme saat dilimini açıkça taşı.
- [x] Regex tarih/saat alanlarını gerçek picker ve takvim doğrulamasıyla değiştir.
- [x] Türkçe ondalık ve para girişini yerelleştirilmiş parser ile işle.
- [x] Yarışan adres katalog isteklerini iptal edilebilir hale getir.

### 5.4 — Erişilebilirlik ve responsive shell

- [x] Warning, danger, muted ve dark brand kontrastlarını WCAG AA seviyesine çıkar.
- [x] Seçilebilir kontrollere `accessibilityState` ekle.
- [x] Review puanını boş başlat; kullanıcı bilinçli seçim yapmadan gönderme.
- [x] Klavye/inset davranışını düzelt.
- [x] Mobil tab'larda ikon, geniş web görünümünde sidebar/rail kullan.
- [x] Kritik ekranlara erişilebilirlik testleri ekle.

### 5.5 — Mesai QR güvenliği

- [x] Manuel token girişini yalnız development/internal build'e sınırla.
- [x] Kamera izni reddedilince sistem ayarlarını açma aksiyonu göster.
- [ ] Fiziksel bulunma ve QR replay senaryolarını yeniden test et.

2026-10-06 geliştirme kapsamı tamamlandı. `[x]` geliştirme kodunu gösterir;
yerel test çalıştırılmadı. QR fiziksel bulunma/replay ve cihaz/ekran okuyucu
senaryoları kullanıcı kararıyla toplu test aşamasına ertelendi. Ayrıntılar ve
kesinti sonrası devam noktası [Adım 5 geliştirme kaydında](step-05-frontend.md).

## 6. Kimlik, işletme güveni ve moderasyon

Amaç: Kullanıcıların hesaplarını geri alabilmesi, çalışanlığın rızaya dayanması ve
sahte işletmelerin doğrudan yayınlanmaması.

### 6.1 — E-posta altyapısı karar noktası

- [x] Provider bağımsız e-posta arayüzü ve development sink oluştur.
- [x] İlk sağlayıcı olarak Gmail'i seç; development sırlarını User Secrets'ta tut,
  üretim secret store gereksinimini belgele.
- [x] Template, retry, manuel bounce takibi ve kalıcı rate-limit yaklaşımını belirle.

### 6.2 — Hesap yaşam döngüsü

- [x] E-posta doğrulama ekle.
- [x] Parola unuttum/sıfırla/değiştir akışlarını ekle.
- [x] Aktif cihaz/oturum listesini ve tekil/tümünü kapatmayı ekle.
- [x] Login throttling/lockout ekle.
- [x] Owner ve SuperAdmin için TOTP MFA ve tek kullanımlık kurtarma kodları ekle.

### 6.3 — Çalışan daveti

- [x] Hash'li, süreli ve tek kullanımlık davet oluştur.
- [x] Kullanıcının kabul/red ekranını ekle.
- [x] Rol ve Employee profilini yalnız kabul transaction'ında oluştur.
- [x] Davet iptal/yenileme ve audit kaydını ekle.

### 6.4 — İşletme doğrulama ve yayın durumu

- [x] Konum token'ını kullanıcı/başvuruya bağla ve tek kullanımlık yap.
- [x] Replay kaydı ve nonce ekle.
- [x] `PendingVerification`, `Verified`, `Rejected`, `Suspended` durumlarını ekle.
- [x] İşletmeyi doğrulama tamamlanmadan keşifte yayınlama.
- [x] GPS kontrolünü kimlik/belge/telefon doğrulamasından ayrı bir sinyal olarak tut.

### 6.5 — Admin güven operasyonu

- [x] İşletme başvuru inceleme, onay, red ve askıya alma ekranı ekle.
- [x] Kullanıcı/yorum/sohbet şikâyeti, kullanıcı engeli ve itiraz akışlarını ekle.
- [x] Bütün yaptırımlara aktör, neden ve audit kaydı ekle.

2026-10-06 geliştirme ve kapanış incelemesi tamamlandı. `[x]` geliştirme teslimini
gösterir, yerel davranış testi sonucu değildir. Hesap güvenliği ve işletme güveni
migration'ları ayrı yedeklerle gerçek geliştirme DB'sine uygulandı; şema,
rowversion, default/check/FK ve benzersiz index metaverisi doğrulandı.
Mevcut işletmeler korunur fakat bağımsız yönetici onayı bekler; GPS onay yerine
geçmez. Gmail gönderimi kapalıdır; canlı teslim ve üretim secret rotasyonu ayrı
yetkilendirme gerektirir. Otomatik bounce/suppression yok; manuel takip yaklaşımı
belgelendi. Statik derleme/typecheck/lint/model kontrolleri başarılıdır; yerel
testler ve sunucular çalıştırılmadı. [Tamamlanma kaydı](step-06-identity-trust.md)
ve [sonraki çalışma notu](step-06-resume.md) bu sınırları içerir.

## 7. Halka açık beta altyapısı ve KVKK kapısı

**2026-10-08: Kullanıcı kararıyla kapsam dışı / atlandı; tamamlandı sayılmaz.**
Proje halka açılmayacak. Aşağıdaki maddeler gelecekte yayın kararı değişirse
yeniden ele alınacak tarihsel plandır; mevcut geliştirme hedefi değildir.

### 7.1 — Veri envanteri ve saklama politikası

- [ ] Kullanıcı, chat, appointment, attendance, push ve location verilerini listele.
- [ ] Her veri için amaç, hukuki sebep, erişim ve saklama süresi belirle.
- [ ] Expo/EAS/Nominatim/TürkiyeAPI aktarım değerlendirmesini kaydet.
- [ ] KVKK aydınlatma, şartlar ve tercih/izin kayıtlarını ekle.

### 7.2 — Veri sahibi işlemleri

- [ ] Hesap/veri dışa aktarma paketi oluştur.
- [ ] Hesap kapatma ve geri alma süresi tanımla.
- [ ] Fiziksel silme/anonimleştirme kurallarını uygula.
- [ ] Süresi dolan session, token, chat ve attendance verileri için purge job'u ekle.

### 7.3 — Gözlemlenebilirlik

- [ ] Liveness ve readiness endpoint'leri ekle.
- [ ] Yapılandırılmış merkezi log, tracing ve metrik ekle.
- [ ] Booking conflict, job backlog, reminder gecikmesi, push receipt, queue wait ve
  SignalR bağlantı metriklerini izle.
- [ ] Kritik eşiklere alarm tanımla.

### 7.4 — Üretim anahtarları ve çoklu instance temeli

- [ ] Data Protection key ring'i kalıcı, ortak ve at-rest şifreli depoya taşı.
- [ ] SignalR backplane/Azure SignalR seçimini uygula.
- [ ] Forwarded headers ve güvenilir proxy listesini yapılandır.
- [ ] Dağıtık cache/rate-limit ihtiyacını uygula.
- [ ] HSTS ve güvenlik header'larını ekle.

### 7.5 — Dağıtım ve felaket kurtarma

- [ ] Staging/production deployment workflow oluştur.
- [ ] Migration, rollback ve compatibility prosedürü yaz.
- [ ] Şifreli otomatik backup ve point-in-time restore yapılandır.
- [ ] RPO/RTO belirle ve restore tatbikatı gerçekleştir.
- [ ] SuperAdmin bootstrap ve secret rotation runbook'u yaz.

### 7.6 — Beta kabul testleri

- [ ] Customer booking/reschedule/cancel uçtan uca testi.
- [ ] Owner/employee appointment ve queue operasyon testi.
- [ ] Tenant negatif güvenlik testleri.
- [ ] Web/native E2E, offline/reconnect ve push testleri.
- [ ] Erişilebilirlik ve temel yük testi.

## 8. İşletme operasyon deneyimi

Amaç: Güvenli çekirdek tamamlandıktan sonra Ayarla'yı günlük işletme kullanımına
uygun bir operasyon aracına dönüştürmek.

### 8.1 — Tekrarlayan çalışma planı

- [x] Haftalık program şablonu modeli ekle.
- [x] Belirli tarih aralığına üretme/uygulama akışını ekle.
- [x] Haftayı kopyalama ve toplu düzenleme ekle.

### 8.2 — Mola, izin ve özel kapanış

- [x] Çalışan molası ve izin kaydı ekle.
- [x] İşletme tatili/özel kapanış ekle.
- [x] Slot ve queue uygunluğunu bu istisnalarla birleştir.

### 8.3 — Takvim arayüzü

- [x] Gün/hafta görünümü oluştur.
- [x] Çalışan ve durum filtresi ekle.
- [x] Randevu detay drawer/modal ve hızlı durum aksiyonları ekle.
- [x] Mobil ve geniş web yerleşimlerini ayrı optimize et.

### 8.4 — Reschedule ve walk-in

- [x] Müşteri ve işletme için kontrollü reschedule akışı ekle.
- [x] Çakışma kontrolünü yeniden kullan.
- [x] Owner/resepsiyonist için manuel walk-in randevu ekle.
- [x] Takvim `.ics` paylaşımı ekle.

### 8.5 — Sınırlı işletme rolleri

- [x] Resepsiyonist, takvim yöneticisi ve finans görüntüleyici ihtiyaçlarını doğrula.
- [x] Kaba role yerine permission/policy modelini ekle.
- [x] Tenant + rol/portal seçimini istemcide destekle.

2026-10-08: 8. paket geliştirmesi tamamlandı. Yeni enum roller yerine mevcut
çalışan üyeliği üzerinde dar permission preset'leri seçildi; mevcut portal/tenant
seçici yeniden kullanıldı. `[x]` geliştirme durumudur, davranış kabulü değildir.
Yerel test yasağı gereği regresyonlar eklenip çalıştırılmadı. Şema/yedek, statik
kontroller ve sonraki oturum sınırları: [8. adım kaydı](step-08-business-operations.md).
7. paket atlandı; 9. paket sonradan ayrıca onaylandı ve aşağıda izlenir.

## 9. Marketplace ve görsel ürün deneyimi

Amaç: Operasyon çekirdeği güvenilir hale geldikten sonra müşteri dönüşümünü ve
keşfi güçlendirmek.

### 9.1 — Misafir keşfi

- [x] Customer auth gate dışında anonim discovery route'u aç.
- [x] Paylaşılabilir işletme URL'leri oluştur.
- [x] Rezervasyon anında giriş/kayıt iste; keşif öncesinde isteme.

### 9.2 — Kategori ve filtre taksonomisi

- [x] Serbest kategori metnini kontrollü katalogla değiştir.
- [x] Kategori, şehir, ilçe, puan, mesafe ve sıralama filtrelerini UI'a ekle.
- [x] Türkçe arama normalizasyonu ve ileride full-text geçişini hazırla.

### 9.3 — İşletme profili ve medya karar noktası

- [x] Medya depolama/CDN sağlayıcısını seç.
- [x] Logo, kapak ve galeri yükleme akışını ekle.
- [x] İşletme açıklaması, telefon, sosyal bağlantı ve olanakları ekle.
- [x] Çalışan fotoğrafı/biyografisi ve hizmet açıklaması ekle.

### 9.4 — Harita ve dönüşüm özellikleri

- [x] Harita görünümü ve yol tarifi ekle.
- [x] Favoriler ve son görüntülenenler ekle.
- [x] Yeniden rezervasyon ve kayıtlı arama ekle.
- [x] Boşalan slot bekleme listesi ve uygunluk bildirimi ekle.

### 9.5 — Çoklu işletme/şube karar noktası

- [x] Eğitim/portföy hedefinde şube ihtiyacını değerlendir ve kararı kaydet.
- Koşullu organization/branch modeli bu kapsamda gerekli bulunmadı; uygulanmadı.
- [x] İleride şube gerekirse mevcut tek-tenant/tek-business varsayımının dönüşüm sınırlarını kaydet.

2026-10-08: 9. paket geliştirmesi tamamlandı; `[x]` davranış kabulü değildir.
Medya sınırlı SQL binary sağlayıcıyla, harita seçili işletmenin OSM piniyle
uygulandı. Full-text/ölçek dönüşümü 10. pakete aittir. Veri koruma/yedek/migration,
native build gereksinimi, ertelenen testler ve devam sınırları
[9. adım kaydında](step-09-marketplace-experience.md) bulunur.

## 10. Ölçek, performans ve ürün büyümesi

- [x] Dashboard, review, admin, moderation ve chat listelerine cursor pagination ekle.
- [x] `openNow` sorgusunu SQL'e taşı; şehir/ilçe ve liste sorgularına indeks ekle.
- [x] API versioning ve mobil geriye uyumluluk politikasını ekle.
- [x] Tek-instance sınırlarını ve çoklu instance/bağlantı/yük kabul planını belgele.
- [ ] Kullanıcı onayıyla ertelenmiş çoklu instance, bağlantı ve yük testlerini çalıştır.
- [x] Varsayılan kapalı ürün analytics event sözleşmesini ve veri sınırlarını tanımla.
- [x] Eğitim/portföy hedefinde ödeme/depozito/abonelik eklememe kararını kaydet.

2026-10-09: 10. paket geliştirmesi tamamlandı; yerel davranış testi/ölçülmüş hız
iddiası değildir. Yedek sonrası üç migration uygulandı, gerçek hesaplar korundu,
derleme/tip/lint/export/model/SQL metadata kontrolleri tamamlandı. Ayrıntılar:
[10. adım teslim kaydı](step-10-scale-performance.md). Toplu testler sonraki
kullanıcı talimatını bekler; 7. paket atlanmış ve yayın kapsamı dışındadır.

## Yayın kapıları

### Kapı A — Teknik stabilizasyon

Paket 0–4 tamamlanır. Oturum izolasyonu, randevu, queue ve bildirim çekirdeğinin
veri doğruluğu güvence altına alınır.

### Kapı B — Kapalı pilot

Paket 5–6'nın temel maddeleri tamamlanır. Gerçek birkaç işletmeyle kontrollü,
destekli kullanım yapılabilir.

### Kapı C — Halka açık beta

Paket 7 tamamen tamamlanır; KVKK, moderasyon, gözlemlenebilirlik, backup/restore,
deploy ve güvenlik kabul testleri geçer.

### Kapı D — Büyüme

Paket 8–10 ihtiyaç ve kullanıcı verisine göre uygulanır. Marketplace ve ölçek
özellikleri, çekirdek güvenilirliği bozmadan eklenir.

## Sıradaki iş

Dördüncü ana adım olan **3 — Canlı sıra yaşam döngüsü** tamamlandı.
İşletme kaydında cihaz konumu beklenirken takılma hatası da ayrı bir ara düzeltme
paketinde giderildi; [kök neden, testler ve devam notu](business-registration-verification-fix.md)
bu paketin kaydını içerir. Ana adım numaraları değişmedi.
Konum servisi düzeltmesinden sonra görülen harita eşleşme hatası da ayrı
[adres arama düzeltmesi ve devam notunda](business-address-geocoding-fix.md)
izlenir; gerçek kayıt sonucu kullanıcı tarafından doğrulanmalıdır.
Çalışan hizmeti ekleme/öneri onayında kültüre bağlı fiyat doğrulama hatası da
ayrı [hizmet doğrulama düzeltmesi ve devam notunda](employee-service-validation-fix.md)
izlenir; gerçek kullanıcı işleminin sonucu kullanıcı tarafından kontrol edilir.
**4 — Bildirim güvenilirliği** geliştirmesi 2026-10-06 tarihinde tamamlandı.
**5 — Ön yüz doğruluk ve erişilebilirlik paketi** geliştirmesi 2026-10-06
tarihinde tamamlandı. **6 — Kimlik, işletme güveni ve moderasyon** geliştirmesi ve
kapanış incelemesi 2026-10-06 tarihinde tamamlandı. Kullanıcı aradaki kesintiden
sonra aynı step-6 branch'inde tamamlanma ve main teslimi için tekrar izin verdi.
Hesap güvenliği, rızaya dayalı davetler, işletme onayı ve moderasyon kaynakları
İngilizce commit'lerle kaydedildi. İki migration yedek sonrasında yerel `Ayarla`
DB'sine uygulandı; eski işletmenin onay bekleme ve audit kaydı doğrulandı.
[Tamamlanma kaydı](step-06-identity-trust.md), [e-posta kurulum sınırı](account-email-setup.md)
ve [sonraki çalışma notu](step-06-resume.md) günceldir. Git tesliminin kesin SHA'sı
son teslim mesajı ve uzak `main` referansından doğrulanır.
Yerel test duraklaması sürer; GitHub otomatik CI testleri açık kalır. 7. adım için izin yoktur.
6. adım sonrası kullanıcı kontrolünde görülen yerel API HTTP/HTTPS port
uyumsuzluğu ayrı bir ara düzeltme olarak ele alındı; kaynak değişikliği ve
çalışma sınırları [yerel API bağlantısı kaydında](local-api-connection-fix.md)
bulunur. Ana adım sırası değişmedi.
Kullanıcının sonraki isteğiyle owner hesabının e-posta ve yeni MFA kurulumu
zorunluluğu yalnız Development ortamında geçici kaldırıldı; SuperAdmin ve yayın
onayı korundu. [Geçici owner giriş kaydı](development-owner-access.md) ayarı ve
geri açma talimatını içerir. Bu değişiklik yeni ana adım değildir.
Her ana adım ayrı `codex/` branch'inde ilerler, önemli alt işler İngilizce
commit'lerle kaydedilir, `main` branch'ine gönderilir ve adım sonunda durulur.

Son geliştirilen ana paket **8 — İşletme operasyon deneyimi**dir. 2026-10-08'de
kullanıcı manuel e-posta kontrollerinin başarılı olduğunu bildirdi; sunucular
kapatıldı. 7. paket eğitim/portföy kapsamı kararıyla atlandı. 8. paket ayrı
`codex/step-08-business-operations` branch'inde geliştirildi; kaynaklar, additive
migration ve statik kontroller tamamlandı. Yerel davranış testleri çalıştırılmadı;
API/frontend kapalı kalır. 9. paket sonradan ayrıca onaylandı.

Son geliştirilen ana paket **9 — Marketplace ve görsel ürün deneyimi**dir.
`codex/step-09-marketplace-experience` branch'inde anonim keşif, kontrollü katalog,
vitrin/görseller, müşteri koleksiyonları ve uygunluk bildirimleri geliştirildi;
yedek sonrası additive migration uygulandı. Yerel davranış testleri hâlâ
çalıştırılmadı. İngilizce commit'ler ve main teslimi sonrası durulur.
10. paket 2026-10-08'de başladı; verilen ara 2026-10-09'da kullanıcı izniyle bitti.
**Son tamamlanan geliştirme paketi 10 — Ölçek ve performans**tır. Ayrı branch
`codex/step-10-scale-performance`, İngilizce commit'ler ve normal main teslimiyle
kapatılır. API/frontend kapalı kalır. Yeni geliştirme veya test kendiliğinden
başlatılmaz; sırada kullanıcı talimatıyla toplu kabul ve hata düzeltme vardır.
[Güncel devam notu](step-10-resume.md) test yasağını ve teslim sınırlarını korur.

2026-10-09 sonraki kullanıcı talimatı: üç yerel kabul aşaması birlikte onaylandı
ve tamamlandı (işlev, web/tek-instance yük, bulgu düzeltme/regresyon).
[Kabul kaydı](post-development-acceptance.md): .NET 684/684, istemci 356/356,
web 4/4, süreli yük 1/1. Son teslim/portföy düzeni kullanıcı tarafından ertelendi;
API/frontend kapalı, yeni talimat beklenir. Çoklu-instance/gerçek cihaz ve
büyük veri sorgu-plan kabulü bu sonuçlarla tamamlanmış sayılmaz.
