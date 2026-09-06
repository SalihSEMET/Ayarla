# Adım 3 devam notu

Bu dosya, limit nedeniyle erken alınan checkpoint sonrasında çalışmayı güvenli biçimde
sürdürmek için bırakıldı. **Adım 3 tamamlanmış sayılmamalıdır.**

## Tamamlanan çekirdek

- Otomatik `NoShow`, hizmet bitişi ve grace süresi sonrasına taşındı.
- `CheckedIn` ve `InProgress` durumları, neden/aktör bilgili değişmez durum geçmişi,
  owner/employee aksiyon API'si ve müşteri iptal nedeni eklendi.
- Pending onay SLA'sı, expiry işi ve yalnız onaylı randevular için reminder gate'i eklendi.
- İşletme saatleri, çalışan takvimi kilidi, müşteri çakışma kontrolü ve güvenli
  çalışan/hizmet pasifleştirme çekirdeği eklendi.
- Booking request anahtarı için sunucu/istemci çekirdeği ve istemci retry koruması eklendi.
- Kendi tenant'ına owner/employee olarak yorum bırakma engeli ve security audit çekirdeği eklendi.
- İstemci lifecycle ekranları ve ortak sunum bileşenleri eklendi.

## Devam edildiğinde ilk yapılacaklar

1. `main` güncellenerek `codex/step-03-appointment-lifecycle-resume` branch'i açılmalı.
2. Kesilen agent değişiklikleri gözden geçirilmeli; özellikle temporal state-machine,
   lifecycle audit ve deactivation predicate'leri doğrulanmalı.
3. `Appointment.BookingRequestId` için EF mapping ve `(CustomerId, BookingRequestId)`
   filtreli unique index tamamlanmalı.
4. Owner/employee/customer appointment sorgularına foreground yenileme ve 409 sonrası
   invalidate/refetch eklenmeli.
5. EF migration üretilmeli. Legacy randevular `LegacyImport` reason ile backfill edilmeli,
   her kayıt için System/LegacyImport history satırı oluşturulmalı ve Pending reminder'lar
   suppress edilmelidir.
6. Migration yerel `Ayarla` SQL Server veritabanına uygulanmalı.
7. Tüm .NET testleri gerçek SQL Server entegrasyon testleriyle; istemci ise `pnpm verify`
   ve web export ile doğrulanmalı.
8. `docs/roadmap.md` içindeki 2.2–2.6 maddeleri ancak tüm kapılar geçince `[x]`
   yapılmalı; ardından İngilizce final commit atılıp `main`e push edilmeli.

## Checkpoint durumu

- Branch: `codex/step-03-appointment-lifecycle`
- Daha önce doğrulanan istemci sonucu: 153/153 Jest testi, typecheck ve lint başarılı.
- Migration henüz yoktur; gerçek SQL testleri ve yerel veritabanı güncellemesi henüz
  tamamlanmamıştır.
