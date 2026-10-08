# Adım 10 — Ölçek ve performans

2026-10-08: Kullanıcı 10. adıma izin verdi. Başlangıç main `a070a7e`;
branch `codex/step-10-scale-performance`.

## Kapsam ve sınırlar

- Dashboard randevuları, public yorumlar, admin işletmeleri ve konuşma listeleri
  için sınırlı keyset/cursor sayfaları; yeni istemci bu endpoint'leri kullanır.
  Eski array endpoint'leri mobil uyumluluk için korunur; sessiz kesme yapılmaz.
- Açık işletme sorgusunu SQL'e taşı; saat dilimi, gece taşması, kapanış ve yaz
  saati sınırlarını koru. Arama ve sayfalama indekslerini ekle.
- Açık v1 route'ları, legacy geçiş ve mobil uyumluluk politikası.
- Kişisel veri toplamayan ürün olay sözleşmesi ve ölçek kabul planı.
- Eğitim/portföy projesine ücretli altyapı veya ödeme sağlayıcısı eklenmez.
  Çoklu instance yayını 7. paketin atlanan altyapısına bağlıdır; bu adımda
  yayın iddiası değil, sınırlar ve sonraki kabul senaryoları belgelenir.
- Yerel davranış/yük/HTTP/UI/SMTP testleri çalıştırılmaz. Statik build, tip/lint,
  EF model ve SQL metadata incelemesi izinlidir. Sunucular kapalı kalır.
- Gerçek hesaplar korunur; additive migration öncesi yedek alınır. Sırlar yok.
- İngilizce commit'ler; paket sonunda branch/main push ve uzak SHA doğrulaması.

Başlangıç limit okuması %53 kullanılmış / %47 kalan; iş maliyeti garantisi değildir.

## Durum

- [~] Cursor API'leri ve istemci listeleri geliştirildi; son inceleme/kabul bekler.
- [~] SQL discovery ve indeks migration'ı kaynakta hazır; DB'ye uygulanmadı.
- [~] v1 alias/uyumluluk kodu geliştirildi; politika belgesi ve analytics sözleşmesi bekler.
- [ ] Statik kontroller, yedek/migration, teslim kaydı.
- [ ] Kullanıcı izniyle davranış/bağlantı/yük kabulü (bu geliştirme turunda yasak).

## Kullanıcı isteğiyle ara verildi

2026-10-08: Kullanıcı devam notu bırakılıp geliştirmenin durmasını istedi.
10. adım **tamamlanmadı**, main'e birleştirilmez. Kaynaklar çalışma branch'inde
checkpoint olarak saklanır. Sonraki çalışma için [devam notunu](step-10-resume.md)
önce oku; mevcut kontrol sonuçlarını final kaynakların doğrulaması sanma.
