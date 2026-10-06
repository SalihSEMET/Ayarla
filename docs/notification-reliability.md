# Bildirim güvenilirliği — geliştirme ve devam notu

2026-10-06. Başlangıç main: `dcfd3b7`.
Branch: `codex/step-04-notification-reliability`.
Kapsam yol haritasındaki **4 — Bildirim güvenilirliği** ana adımıdır.

## Güncel kurallar

- Kullanıcı bu ana adım için izin verdi; adım 5 için izin yoktur.
- Her ana adım ayrı `codex/` branch'inde; önemli alt işler İngilizce commit.
- Tamamlanan ana adım main'e merge/push edilir, remote doğrulanır ve durulur.
- Ana adımlar bitene kadar yerel test, Jest, `dotnet test`, test içeren `verify`,
  manuel HTTP/UI senaryosu ve cihaz teslim denemesi yapılmaz.
- GitHub otomatik CI testleri açık kalır. Test kodu/sözleşmeleri CI için korunur;
  derleme ve statik kontroller davranış testinin yerine geçmiş sayılmaz.
- Limit yeterli değilse uyarı ve checkpoint bırakılır. Başlangıç kullanım %29,
  kalan %71; kesin maliyet garantisi değildir.
- Sırlar ve kişisel kullanıcı verileri Git'e yazılmaz. Geçerli DB kullanıcı
  kayıtlarına test hesabı/verisi eklenmez; sunucular kullanıcı istemedikçe açılmaz.

## Geliştirme paketleri

- [x] 4.1 Cihaz kaydı retry/token rotation, tekrar gösterim engeli ve güvenli hedef URL.
- [ ] 4.2 Kullanıcı bazlı genel inbox, okundu bilgisi, cursor sayfalama ve unread count.
- [ ] 4.3 İşlemle birlikte kaydedilen kanal bazlı outbox, lease ve kontrollü retry.
- [ ] 4.4 Expo ticket/receipt saklama, cihaz pasifleştirme ve teslim sonucunu ayırma.
- [ ] 4.5 Randevu/sıra/sohbet üreticileri, ortak inbox UI/badge ve bildirim tercihleri.

## Doğrulama durumu

Geliştirme sürüyor. Bu ana adımda yerel test çalıştırılmadı; başarılı test veya
gerçek cihaz teslimi iddiası yoktur. Migration ve derleme durumu kapanışta
ayrı kaydedilecek. GitHub CI sonucu yerel test sonucu olarak yazılmayacak.

4.1 checkpoint: TypeScript `tsc --noEmit` geçti. ESLint, mevcut node_modules
içindeki eksik `@babel/helper-validator-identifier` nedeniyle başlayamadı;
frozen-lockfile/ignore-scripts kurulum bağımlılığı henüz onarmadı. Test yok.
Native tekrar gösterim koruması kullanıcıya bağlı, süre/adet sınırlı bir SecureStore
indeksidir; işletim sistemi arka plan gösterimi için exactly-once garantisi değildir.
