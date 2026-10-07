# Adım 6 — Kesinti sonrası devam kaydı

## Son operasyon — Veritabanı sıfırlama ve manuel kontrol, 2026-10-07

Kullanıcı tüm Ayarla veritabanını drop edip sunucuları açmayı istedi. Kurtarma
yedeği alındı; yalnız `localhost\SQLEXPRESS` / Ayarla silinip 19 migration ile
boş yeniden kuruldu. API 5165 ve ön yüz 8081 portlarında kullanıcı kontrolü için
açıldı. Eski hesaplar silindi; yeniden kayıt gerekir. Agent HTTP/UI/SMTP testi
yapmadı. E-posta ayar okuma farkı sürüyor, eski credential sessizce etkinleştirilmedi.
Güncel kurtarma/başlangıç/port kaydı: [development-database-reset.md](development-database-reset.md).
Bu operasyon kaydı aşağıdaki tarihsel "sunucular kapalı" ifadelerinin önündedir.
7. adım için ayrı izin beklenir; bu kullanıcı talimatı ana adım geliştirmesi değildir.

## E-posta canlı akış takibi — 2026-10-07

Kullanıcı 7. adımdan önce gerçek doğrulama e-postaları ve kodla şifre kurtarma
akışını istedi. Güncel kayıt: [account-email-resume.md](account-email-resume.md).
E-posta geliştirmesi ve ekleyici migration tamamlandı. Kullanıcı gizli Gmail
girişinden sonra kendi terminalindeki `-CheckOnly` çıktısını paylaştı; gönderim ve
rotation beyanı dahil tüm durumlar True. Agent aynı görünen yolda eski kapalı
ayarlar okuyor; farkın kök nedeni kesinleştirilmedi. Kullanıcı çıktısı yerel kurulum
kaydı olarak kabul edildi; gizli ayarlar agent tarafından yeniden yazılmadı.
Sonraki API sürecinin etkin ayarını ayrıca belirle, eski şifreyi sessizce açma.
İngilizce commit'ler ayrı `codex/complete-account-email-flows` branch'inde;
geliştirme paketi non-force push/merge ile main'e teslim edilir, uzak SHA doğrulanır
ve durulur. Gerçek teslim SHA'sını Git çıktısından oku. Sunucular kapalıdır;
SMTP/alıcı kutusu veya yerel davranış testi yapılmadı, test yasağı sürüyor.
7. adım başlamadı; kullanıcı ayrı izin verene kadar bekle.
Aşağıdaki kayıtlar önceki teslimlerin tarihsel durumunu anlatır.

## Son owner veri/konsol düzeltmesi — 2026-10-07

Güncel devam kaydı: [Owner HTTP tenant ve web erişilebilirlik düzeltmesi](owner-data-tenant-fix.md).
Kullanıcı bu prompt'a özel test izni verdi. Request context'in JWT validation
sırasında erken oluşturulması giderildi; SVG ve gizli ekran odak uyarıları düzeltildi.
276 backend, 89 ilgili istemci ve 4 gerçek web DOM testi başarılı. Düzeltme ayrı
`codex/fix-owner-data-tenant-context` branch'inden İngilizce commit'lerle main'e
teslim edilir, sunucular kullanıcı kontrolü için 5165/8081'de tekrar açılır.
Gmail kapalı kalır. Sonraki adımlar için test yasağı sürer; 7. adım hâlâ başlamadı.
Aşağıdaki önceki kayıtlar tarihsel durumdur. Yeni gelişmeden önce son Git ve
sunucu durumunu tekrar kontrol et; portların açık kalacağını varsayma.

## Son kullanıcı değişikliği — Geçici owner girişi, 2026-10-06

Kullanıcı işletme hesabında e-posta/şifreyle kullanımı istedi. E-posta ve yeni MFA
kurulumu zorunluluğu yalnız Development ortamında
`BusinessOwnerAccess:RequireVerifiedAccount=false` ile geçici kaldırıldı.
SuperAdmin, önceden etkinleştirilmiş MFA ve işletme yayın onayı korunuyor.
[Ayar, güvenlik sınırları ve teslim kaydı](development-owner-access.md) günceldir.
API yeni Release koduyla yeniden başlatıldı; 5165/8081 kullanıcı kontrolü için
açık. Eski access token için yeniden giriş gerekir. Yerel test yasağı ve Gmail
duraklatması sürer. Bu ara değişiklik main'e gönderilir ve durulur; 7. adım için
hâlâ izin yoktur. Aşağıdaki ana adım notları tarihsel geliştirme durumunu anlatır.

## Son kullanıcı kontrolü ve ara düzeltme — 2026-10-06

6. adım kapanışından sonra kullanıcı sunucuların açılmasını, ardından işletme
kaydındaki API bağlantı hatasının çözülmesini istedi. API HTTP 5165 üzerinde
açıktı; ön yüz API ortam ayarı aktarılmadığı için HTTPS 7181'e gidiyordu.
`codex/fix-local-api-connection` branch'inde yerel development web varsayılanı
hizalandı, açık HTTPS/uzak API adresleri korundu. Kod commit'i `7f5f0f6`;
[ara düzeltme kaydı](local-api-connection-fix.md) kapsamı ve devam noktasını içerir.

Ön yüz doğru API ayarıyla yeniden açıldı; API korunarak kullanıcı kontrolü için
5165/8081 sunucuları açık bırakılır. Gmail gönderimi kapalıdır. Typecheck/lint
başarılı, yerel davranış testi çalıştırılmadı; GitHub otomatik CI açık kalır.
Bu ara düzeltme main'e teslim edilir ve durulur. **7. adım için hâlâ izin yoktur.**
Aşağıdaki kapanışta geçen "sunucu başlangıcı yapılmadı" ifadesi yalnız önceki
6. adım geliştirme/kapanış işlemlerini anlatır; sonraki kullanıcı iznini kapsamaz.

## Güncel durum — 2026-10-06 tamamlanma kaydı

Kullanıcı geri dönerek altıncı adımın tamamen bitirilmesini istedi. Önceki bekleme
talimatı kaldırıldı. **6. adımın geliştirmesi ve kapanış incelemesi tamamlandı.**
Aşağıdaki kesinti/Git/bekleyen işler bölümleri tarihsel kayıttır; bu bölüm ve
`docs/step-06-identity-trust.md` belgesinin son tamamlanma bölümü onları geçersiz kılar.

- Son salt-okunur şema metaveri kontrolü tamamlandı: iki migration, dört yeni tablo,
  durum default/check'leri, rowversion, FK ve benzersiz index'ler doğrulandı.
  Bir yerel eski işletme ve onun legacy-review audit kaydı korunuyor; işletme Pending.
- Son kaynak incelemesinde kilit sonrası tracked kayıtlar reload edildi; kayıt + ilk
  oturum transaction'ı atomik tamamlanıyor; mevcut actor/suspension denetimleri eklendi.
  Son kaynak düzeltmesi: `fc4cd10`.
- Build 0 warning/error; typecheck/lint/whitespace ve EF model uyumu başarılı.
  Yerel test, SMTP, test DB, HTTP/UI veya sunucu başlangıcı yapılmadı.
- Yol haritasındaki 6.x geliştirme kutuları güncellendi. Test başarısı veya üretime
  hazır sürüm iddiası yok; GitHub CI sonucu görülmeden başarılı sayılmaz.
- Bu kapanışın son işlemi branch push + non-force main merge/push + uzak SHA
  doğrulamasıdır. Gerçek teslim SHA'sını son asistan mesajı ve `git log` / uzak
  `main` referansından oku; bu belgeye kendi commit SHA'sını yazmak için döngü oluşturma.
- **7. adım başlamadı.** Sonraki kullanıcı talimatını bekle. Kullanıcı izin verirse
  sıradaki paket "Halka açık beta altyapısı ve KVKK kapısı"dır.
- Gmail gönderimi kapalı, sırlar yerel User Secrets'ta. Ayrı izin olmadan maili veya
  sunucuları açma; eski işletmeyi incelemeden onaylama. Önceki test yasağı sürüyor.

## Son talimat ve durma noktası

2026-10-06: Kullanıcı gitmesi gerektiğini söyledi, bir devam dosyası oluşturulmasını
ve geliştirmenin bırakılmasını istedi. Bu talimat önceki "6. adımı tamamlayıp main'e
al" isteğinin yürütülmesini durdurur. Yeni bir "devam et" talimatı gelmeden
geliştirmeye, testlere, sunucu başlatmaya veya main teslimine devam etme.

**Adım 6 kapanışı tamamlanmadı; main'e birleştirilmedi.** Kodun büyük bölümü
geliştirildi, iki migration yerel geliştirme DB'sine uygulandı. Son inceleme,
şema metaveri kontrolü, tamamlanma belgeleri ve GitHub teslimi hâlâ gerekiyor.
7. adım için izin yok.

## Çalışma kuralları

- Aynı `codex/step-06-identity-business-trust` branch'inde devam et. Adım ortasında
  yeni branch açma; yeni ana adım için ayrı `codex/` branch kullan.
- Önemli alt işleri İngilizce Conventional Commit mesajlarıyla kaydet.
- Adım bütünüyle bittiğinde branch'i gönder, main'e birleştir, main'i gönder ve
  uzak commit SHA'sını doğrula. Sonra dur ve sonraki adım için izin bekle.
- Kullanıcının kararıyla ana adımlar bitene kadar yerel davranış testleri yok:
  `dotnet test`, Jest, `pnpm verify`, HTTP/UI/cihaz senaryoları, test DB ve SMTP
  denemesi çalıştırma. Test spesifikasyonları yazılabilir ama yerelde çalıştırılmaz.
- Derleme, TypeScript, lint, kaynak/migration SQL incelemesi, EF model metaveri
  kontrolü ve gerçek geliştirme şemasının uygulanması bu yasağın dışında.
  GitHub otomatik CI açık; sonucu görmeden başarılı ilan etme.
- Ön yüz/arka yüz kullanıcı istemedikçe açılmaz. Bu oturumda hiç başlatılmadı.
- Gmail gönderimi kapalı kalır. Parola/sender bilgisi User Secrets'tadır;
  dosyaya, komut argümanına, loga veya Git'e kopyalama. User Secrets'i topluca
  listeleme, kullanıcıdan tekrar şifre isteme. Açığa çıkan uygulama parolasının
  değiştirildiğini varsayma. Canlı gönderim/üretim secret rotasyonu ayrı karar.
- Gerçek hesap, adres, koordinat ve sırları dış servislere gönderme.
- İşe yeniden başlamadan kullanım limitini kontrol et; yetersizse kullanıcıyı uyar.
- İstemci talimatı: `apps/ayarla-client/AGENTS.md` ve tam sürüm Expo dokümanı
  `https://docs.expo.dev/versions/v57.0.0/` okunmadan istemci kodu yazma.
- Kullanıcının mevcut değişikliklerini koru; force push/reset/temizleme yapma.

## Git durumu

- Son tamamlanan ana adımın main commit'i: `f1d36ac34077678e44ec121b70d858f17d93dd31`.
  Durma anında yerel `main` ve daha önce alınmış `origin/main` bu SHA'da.
  Bu durma işleminde ağdan yeniden fetch yapılmadı.
- Önceki uzak step-6 checkpoint'i: `301ac7b`.
- Bu devam oturumunda yerel olarak kaydedilen özellik commit'i: `dbb96c3`
  (`feat(trust): add consent-based invitations and audited moderation workflows`).
- Son güvenlik kodu commit'i: `15502ee`
  (`fix(trust): enforce live session revocation and consistent moderation locks`).
- Yeni regresyon spesifikasyonları ve bu kesinti kaydı ayrıca yerel commit'lere
  alınır. `git log` ile gerçek güncel HEAD'i oku; belgeye kendi commit SHA'sını
  eklemek için sonsuz yeni commit üretme.
- Bu devam oturumunun yeni commit'leri **henüz push edilmedi**. Main değiştirilmedi.
  Teslim aşamasında kullanıcı/uzak repo değişikliklerini önce kontrol et.

## Geliştirilen kod

### Hesap güvenliği / e-posta (önceki checkpoint)

Doğrulama ve parola kurtarma/değiştirme, tek kullanımlık hash'li tokenlar,
kalıcı lockout, TOTP MFA/kurtarma kodları, cihaz/oturum aileleri, security revision
ve aile iptal kayıtları, ayrıcalıklı owner/admin için doğrulanmış e-posta + MFA,
korumalı e-posta outbox'ı ve kapalı Gmail SMTP altyapısı mevcut.

### Çalışan davetleri

- Hash'li 256-bit davet token'ı, 24 saat süre, alıcı hesabına bağlama,
  iptal/yenileme ve gerekçeli audit kayıtları.
- Doğrulanmış e-postalı alıcının açık kabul/red ekranı güven merkezinde.
- Çalışan profili ve rol yalnız kabul transaction'ında birlikte oluşturulur.
  Oturumlu alıcı gelen davetler ekranından kabul edebilir; e-posta linki
  kullanılırsa ayrıca token doğrulanır. Tek kullanımlılık davet kaydında korunur.
- Owner ekip ekranı artık doğrudan rıza dışı çalışan oluşturmaz, davet gönderir.
  Eski doğrudan oluşturma yolu fail-closed. Mevcut çalışanlar silinmez.
- Yenilemede eski link geçersizleşir. Pasif çalışan profili sessizce yeniden
  etkinleştirilmez. E-posta gönderimi kapalı olduğu için outbox gönderilmez.

### İşletme başvurusu ve yayın

- Konum kanıtı başvuru GUID'i, normalize sahip e-postası, nonce, tam adres ve süreye
  bağlandı; kayıt transaction'ında tüketilen kanıt kaydı oluşturuluyor.
- PendingVerification / Verified / Rejected / Suspended durumları ve owner itirazı.
- Admin onayı için GPS dışında bağımsız doğrulama kanıtı açıklaması zorunlu;
  owner e-postası + MFA tamamlanmalı. GPS işletme kimliği kanıtı değildir.
- Keşif, yeni randevu/uygunluk, sıraya yeni katılım ve yeni mesajlaşma için
  Verified ve aktif/askıya alınmamış işletme sahibi kontrolü.
- Eski randevu/sıra/sohbet geçmişi silinmez, mevcut randevular kendiliğinden iptal
  edilmez. Yerel eski işletmeler artık yönetici incelemesi bekler; otomatik onay yok.

### Moderasyon ve canlı bağlantı güvenliği

- Kullanıcı/yorum/mesaj şikâyeti; admin kararları, içerik gizleme, hesap askıya
  alma, yetkili itiraz, yaptırımı koruma/kaldırma ve aktör/neden audit kayıtları.
- Aynı hedefte etkin yaptırım varken ikinci karar ilkini yanlışlıkla kaldıramaz.
  Gizlenen içerik kanıt için tutulur; yorum puan özeti gizli içerikleri dışlar.
- Kullanıcı engeli iki yönde yeni mesajlaşmayı durdurur; geçmiş ve gerçek
  randevuya dayalı yorum hakkı silinmez.
- Askıya alınan kullanıcı kurtarma/güvenlik ve kendi kararına itiraz erişimini
  kaybetmez; normal operasyonlar kapatılır. İstemci buna uygun güven merkezi gösterir.
- İtiraz/karar kilit sırası kullanıcı -> işletme -> şikâyet olacak şekilde düzeltildi.
  Arşivlenmiş içerik mevcut şikâyet/itiraz listesini bozmaz; itiraz içeriği yeniden
  etkinleştirmez.
- SignalR global hub filtresi her çağrıda mevcut hesap/revision/aile/oturum/rol/MFA
  durumunu ve JWT süresini kontrol eder. Bildirim/reminder/mesai QR gönderimleri
  yalnız o anda yetkili bağlantıları hedefler. Registry tek-process'tir; dağıtık
  altyapı sonraki ana adımın konusudur.
- Sohbet gruplarına mesaj gövdesi yerine `ConversationChanged` gönderilir;
  istemci veriyi güncel erişim kontrolüyle yeniden alır. Eski alınmış içerik geri
  çağrılmaz. Askıya alma oturumları iptal eder ve security revision artırır.

## Veritabanı — uygulandı, son metaveri incelemesi bekliyor

Gerçek geliştirme DB'si: **Ayarla / localhost\SQLEXPRESS**; Windows Trusted
Connection. `master` uygulama DB'si değildir. Bağlantı yerel gizli yapılandırmada.

Uygulanan migration'lar:

1. `20261006083925_AddAccountSecurityLifecycle` — önceki checkpoint'te uygulandı.
2. `20261006092948_AddBusinessTrustAndModeration` — bu oturumda yedek sonrasında
   uygulandı; EF çıktısı `Applying migration ... Done.` ile başarılı.

Yeni migration dört tabloyu (EmployeeInvitations, ConsumedLocationProofs,
ModerationReports, UserBlocks), gerekli kolon/index/rowversion/check'leri ekler.
Mevcut işletmeler PendingVerification'a alınır; neden/tarih ve
`business.legacy-review-required` audit olayı yazılır. Audit aktörü Guid.Empty
burada açıkça sistem migration'ını temsil eder, kullanıcı taklidi değildir.
Forward SQL incelendi; veri silen/drop eden adım yok.

Yeni başarılı `COPY_ONLY`, `CHECKSUM`, `NOFORMAT`, `NOINIT` yedeği:

`C:\Program Files\Microsoft SQL Server\MSSQL17.SQLEXPRESS\MSSQL\Backup\Ayarla_before_business_trust_20261006_7bf849c3.bak`

Önceki ayrı hesap güvenliği yedeği de korunuyor:
`Ayarla_before_account_security_20261006_98958a49.bak`.
Restore tatbikatı yapılmadı; test kısıtı nedeniyle başarılı restore iddiası yok.

**Durma talimatı yeni şemanın salt-okunur son tablo/default/check/migration/audit
metaveri kontrolünden önce geldi. İlk kalan iş budur.** Kullanıcı kayıtlarını veya
e-postalarını çıktıya dökme; şema ve toplu sayım yeterli. Migration'ı geri alma,
DB silme ya da kullanıcı senaryosu çalıştırma.

SQLcmd yolu:
`C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE`.
SQL/EF ve Git yazma komutları sandbox nedeniyle kapsamlı ama hedefi açık
escalation gerektirebilir. Sandbox SQL SSL/network hatasını DB arızası sanma.

## İzin verilen kontrollerin son sonucu

- `dotnet build Ayarla.slnx --no-restore -warnaserror`: başarılı, 0 warning/error.
  Yeni test projeleri yalnız derlendi; hiçbir test yürütülmedi.
- `pnpm --dir apps/ayarla-client typecheck`: başarılı.
- `pnpm --dir apps/ayarla-client lint`: başarılı (pnpm junction erişimi için escalation).
- `dotnet ef migrations has-pending-model-changes --project Ayarla.Infrastructure
  --startup-project Ayarla.WebAPI --no-build`: bekleyen model değişikliği yok.
- Migration ileri SQL ve kaynak incelemesi yapıldı; `git diff --check` başarılıydı.
- Yeni SQL regresyon kaynakları: token tüketim/refresh-revoke yarışları,
  lockout/TOTP/recovery replay, alıcıya bağlı tek kullanımlık davet,
  red/iptal/yenileme, proof tüketimi/yayın kapısı, işletme karar/itirazı,
  block/suspension/restore ve arşivli mesaj itirazı.
- Yeni canlı bağlantı ve mevcut kayıt ekranı spesifikasyonları eklendi/güncellendi.
  Bunlar **yerelde çalıştırılmadı**; CI veya kullanıcı talimatlı son test aşaması
  için kaynak dosyalarıdır. Derlenmesi davranışlarının doğru olduğu kanıtı değildir.
- Bu oturumda test DB, HTTP/UI/cihaz testi, SMTP bağlantısı, gerçek e-posta,
  harita çağrısı veya sunucu başlangıcı yapılmadı. CI sonucu görülmedi.

## Kullanıcı döndüğünde kalan sıra

1. Bu belgeyi ve `docs/step-06-identity-trust.md` belgesini oku; Git durumunu,
   güncel talimatları ve kullanım limitini denetle. Önceki özellikleri baştan yazma.
2. Uygulanan son migration'ın salt-okunur şema/metaveri denetimini tamamla.
3. Son kaynak incelemesini tamamla: rol/tenant/recipient sınırları, transaction
   kilit sırası, canlı oturum filtresi ve broadcast alıcı seçimi, moderasyon
   audit/itirazı ve geriye uyumlu regression fixture'ları. Testleri yürütme.
4. Gerekli bir düzeltme varsa yalnız 6. adım kapsamını düzelt, anlamlı İngilizce
   commit at. Derleme/typecheck/lint/whitespace/model kontrollerini gerekirse tekrarla.
5. `docs/roadmap.md` 6.x kutuları ve son durumunu gerçekten tamamlanan geliştirmeyi
   yansıtacak şekilde güncelle; test doğrulamasının ertelendiğini ayrı belirt.
   `docs/step-06-identity-trust.md` belgesine doğru tamamlanma kaydı ekle.
6. Çalışma ağacı temiz olduğunda branch'i push et, uzak main'in kullanıcı tarafından
   değişmediğini kontrol et, güvenli `--no-ff` merge + main push yap ve uzak SHA'yı
   doğrula. Force/reset kullanma. GitHub CI sonucunu görmeden başarılı deme.
7. Kullanıcıya 6. adımın teslimini, eski işletmelerin onay beklemesini, kapalı Gmail'i
   ve ertelenen testleri açıkla. **7. adıma geçme, izin bekle.**

Üretim e-posta sağlayıcısı/secret rotasyonu/canlı teslim ve manuel bounce
operasyonları için `docs/account-email-setup.md` kaydı geçerlidir. Bu geliştirme
checkpoint'i üretime hazır veya uçtan uca test edilmiş sürüm diye sunulmaz.
