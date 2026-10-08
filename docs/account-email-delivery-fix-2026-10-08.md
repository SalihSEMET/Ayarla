# E-posta gönderim hatası — teşhis, düzeltme ve test kaydı

## Yetki ve kapsam

2026-10-08'de kullanıcı API/frontend'in kapatılmasını, gönderilemeyen doğrulama
e-postasının ayrıntılı test edilip düzeltilmesini istedi. **Yalnız bu prompt**
için davranış testi ve bilgisayar erişimi izni verdi. Bu izin sonraki adımlara
taşınmaz. Branch: `codex/fix-gmail-delivery-failure`. 7. adım başlamadı.

Mevcut Ayarla veritabanı sıfırlanmadı; hesaplar korundu. İzole test veritabanları
oluşturuldu ve yalnız testlere ait doğrulanmış GUID/prefix hedefleri temizlendi.
Şifre, alıcı adresi, doğrulama bağlantısı/kodu veya ham SMTP yanıtı çıktıya/Git'e
yazılmadı. Gmail gelen kutusuna/IMAP'e erişilmedi. Güvenlik duvarı, antivirüs,
Windows konum ayarları ve TLS sertifika doğrulaması değiştirilmedi.

## Kanıtlanan neden

1. Gmail sağlayıcısı ve gönderim/rotation ayarları etkin. Gerçek kuyrukta
   `verify-email` kaydı vardı: `AttemptCount=2`, `LastErrorCode=delivery-failed`,
   SMTP kabul zamanı boş. Hangfire görevi düzenli çalışıyordu.
2. API ile aynı Data Protection uygulama kimliği kullanılarak korunan içerik
   açılabildi ve alıcı biçimi geçerli bulundu. İçerik/alıcı/token yazdırılmadı.
3. MailKit'in mevcut `smtp.gmail.com:587` / required STARTTLS bağlantısı,
   kimlik doğrulamaya ulaşmadan `TimeoutException` ile başarısız oldu. Genel
   catch bunu `delivery-failed` diye kaydediyor, asıl kategoriyi gizliyordu.
4. Aynı makinede TCP bağlantısı hem 587 hem 465 için kurulabildi; sadece TCP
   erişimi SMTP oturumunun çalıştığını göstermiyor. DNS bu kontrolde IPv4 döndürdü.
5. Aynı yerel uygulama şifresiyle 465 / implicit TLS bağlantısı güvenli şekilde
   kuruldu ve Gmail kimlik doğrulaması başarılı oldu. Dolayısıyla gözlenen
   başarısızlığın nedeni yanlış şifre değildi.

587 yolundaki takılmanın ISP, router veya yerel ağ filtrelerinden hangisinden
kaynaklandığı kesinleştirilmedi. Windows/ISP kaynaklı belirli bir neden varmış
gibi sunma. Kanıtlanan uygulama kusuru çalışan diğer güvenli Gmail portunun
desteklenmemesi ve taşıma zaman aşımının genel hata altında kaybolmasıydı.

## Düzeltmeler

- `AccountEmail:Gmail:SmtpPort`: varsayılan **465 / SslOnConnect**; alternatif
  **587 / required StartTls**. Başka portlar ve şifresiz/opportunistic TLS yok.
  Host yalnız `smtp.gmail.com`; normal sertifika doğrulaması devam ediyor.
- Yerel User Secrets'te sadece SMTP portu `465` kaydedildi. Bu promptta şifre
  yeniden yazılmadı. Gizli ayarlar Git'e eklenmedi.
- Gmail yardımcısı `-SmtpPort` seçeneğini kaydedip geri okur; `-CheckOnly`
  şifreyi göstermeden portu da raporlar. Helper hâlâ SMTP bağlantısı kurmaz.
- SMTP zaman aşımı, TLS, socket, protokol ve I/O hataları sabit güvenli kodlarla
  ayrıştırılır. API başlangıcı sağlayıcı/gönderim durumu/portu bildirir; gönderim
  kapalıysa açık bir operasyon uyarısı vardır. Parola/alıcı loglanmaz.
- Başarısız gönderim, bounded backoff / attempt budget / lease kurallarını
  korur. SMTP kabulünden sonra payload silinir. Belirsiz DATA sonucu üzerine
  ikinci porta otomatik gönderim yapılmaz; çift e-posta riski artırılmadı.

### Ayrıntılı testte bulunan ikinci hata

Şifre sıfırlama ile refresh eşzamanlıyken gerçek SQL testinde deadlock oluştu.
Reset kullanıcı satırını kilitleyip oturumları kapatırken refresh'in oturum
yazımı/FK kontrolü ters kilit sırasına girebiliyordu. Refresh artık aynı kullanıcı
kilidini önce alır; önceden izlenen kullanıcı ve oturum yeniden yüklenir, işlem
tek transaction içinde tamamlanır. Aynı refresh attempt'i idempotent kalır.
Expired/reuse reddinde daha önce kaydedilmiş iptaller commit edilir; ret yanıtı
transaction rollback'iyle eski oturumu yeniden kullanılabilir hale getirmez.

## Son test sonuçları

| Paket | Sonuç |
| --- | --- |
| Architecture/API paketinin tamamı; gerçek SQL HTTP akışları dahil | **297 geçti**, canlı opt-in testi varsayılan koşuda atlandı |
| Ayrı açık opt-in canlı Gmail HTTP/kuyruk testi | **1 geçti**, 3 e-posta SMTP tarafından kabul edildi |
| Seçili SQL hesap güvenliği + oturum testleri | **23 geçti** |
| Ön yüz şifre kurtarma formu | **3 geçti** |
| Toplam farklı geçen test vakası | **324** |

- API yolculuğu: kayıt → korunan outbox → dispatcher → e-posta doğrulama →
  yanlış/doğru kurtarma kodu → reset-only grant → şifre sıfırlama → grant replay
  reddi → eski oturumun reddi → yeni şifreyle giriş → güvenlik bildirimi.
- SQL kuyruk testleri: SMTP timeout sonrası içerik korunması, backoff sırasında
  yeni deneme yapılmaması, başarılı retry, tek kabul, kapalı gönderimde sıfır
  deneme, süresi dolmuş doğrulamanın gönderilmemesi ve retention temizliği.
- Güvenlik testleri: 5 yanlış kod sınırı, cooldown/yeniden gönderme, süre sonu,
  eşzamanlı kod/bağlantı tüketimi, MFA'nın korunması, reset/refresh yarışı,
  family revoke yarışı, eşzamanlı aynı attempt'in idempotent olması, stale
  izlenen oturumun yeniden yüklenmesi ve reuse iptalinin kalıcı olması.
- Reset/refresh yarışı aynı testte **4 yeni izole veritabanıyla** tekrarlandı.
- HTTP testinde gerçek hız sınırı devre dışı bırakılmadı; canlı akış 10 istek
  sınırı içinde kaldı. Ek replay senaryoları ayrı SQL testlerinde kontrol edildi.
- Canlı test yalnız **yapılandırılmış gönderici hesabının kendisine** gönderir;
  başka alıcıyı reddeder. `AYARLA_TEST_GMAIL_LIVE=1` ve `AYARLA_TEST_SQLSERVER`
  birlikte verilmedikçe çalışmaz. CI varsayılanında canlı e-posta yoktur.
- PowerShell helper AST/syntax ve Git whitespace kontrolleri başarılı.

## Gerçek bekleyen mesajın kurtarılması

Kullanıcının daha önce istediği bekleyen doğrulama, gerçek Ayarla DB'si ve aynı
Data Protection key ring'i ile **asıl dispatcher/transport üzerinden** işlendi.
Üçüncü toplam denemede Gmail kabul etti:

- `DeliveredAtUtc = 2026-10-08 07:55:59.7941771`
- `AttemptCount = 3`, `LastErrorCode = NULL`, `PermanentlyFailed = false`
- `ProtectedPayload` temizlendi; lease serbest bırakıldı.

Toplam canlı gönderim: 3 izole test e-postası + bu 1 bekleyen mesaj. SMTP kabulü
gelen kutusu/spam teslimi veya okundu kanıtı değildir. Kullanıcıya gelen kutusu
teyidi soruldu; yanıt yoksa geldiğini varsayma.

## Teslim ve devam

- İngilizce Conventional Commit'lerle ayrı branch; ardından non-force
  merge/push ile main teslimi. Parola ve geçici tanılama aracı commit edilmez.
- İzole e-posta DB'lerinin temizlendiği metaveriyle kontrol edildi.
- API (`5165`) ve frontend (`8081`) kapalı bırakılır; kullanıcı istemeden açma.
- Gelecek API başlangıcı mevcut yerel Gmail ayarlarıyla 465/TLS kullanır.
  Manuel doğrulama için mevcut hesap korunuyor; tekrar DB drop gerekmez.

Kaynaklar: [Google SMTP portları](https://knowledge.workspace.google.com/admin/gmail/send-email-from-a-printer-scanner-or-app),
[MailKit güvenli bağlantı API'si](https://mimekit.net/docs/html/M_MailKit_Net_Smtp_SmtpClient_ConnectAsync_2.htm).
