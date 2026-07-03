# 🚀 Ayarla - B2B2C Randevu Pazar Yeri ve İşletme Yönetim Platformu

**Ayarla**, hizmet sektöründeki randevulu işletmeler (kuaförler, güzellik merkezleri, salonlar) ile son kullanıcıları tek bir ekosistemde buluşturan, yeni nesil bir SaaS pazar yeri (marketplace) platformudur. 

Geleneksel, katı randevu sistemlerinin aksine Ayarla; çalışanlara kendi hizmet sürelerini ve kotalarını belirleme otonomisi sunarken, işletme yöneticilerine gelişmiş ciro takibi ve personel mesai yönetimi sağlar.

## 🏗 Mimari ve Teknoloji Yığını

Proje, yüksek trafikli pazar yeri aramalarını ve işletmelerin izole veri güvenliğini aynı anda sağlayabilmek için **Hibrit Multi-Tenant (Shared + Isolated Schema)** veritabanı mimarisiyle tasarlanmıştır.

* **Backend:** .NET 10 ASP.NET Core Web API
* **Mimari Yaklaşım:** Clean Architecture & N-Layer (Domain-Driven Design prensipleriyle)
* **Veritabanı:** SQL Server & Entity Framework Core (Code-First)
* **Frontend / Mobil:** React Native (Expo) - Tek kod tabanı ile Web, iOS ve Android.
* **Gerçek Zamanlı İletişim:** SignalR
* **Kimlik Doğrulama:** Custom JWT & Refresh Token (ASP.NET Identity kullanılmadan, esnek rol/tenant tabanlı yetkilendirme)
* **Kimlik Tanımlayıcılar:** Index parçalanmasını önlemek için optimizasyonlu `Sequential GUID`

## ✨ Çekirdek Özellikler

* **Dinamik Şema Yönlendirmesi:** `dbo` (Shared) şeması üzerinden milisaniyeler içinde global pazar yeri araması yapılırken, randevu ve operasyon anında `tenant_{Id}` şemalarına dinamik Context Switch.
* **TOTP Tabanlı Dinamik QR Mesai Sistemi:** Personel giriş/çıkış loglarını manipülasyondan koruyan, 30 saniyede bir şifrelenmiş zaman damgasıyla yenilenen SignalR destekli QR okuma sistemi.
* **Gelişmiş Çakışma Yönetimi:** Yüksek eşzamanlılıklı (High Concurrency) randevu taleplerinde çakışmaları önleyen kilit (lock) algoritmaları.
* **Çalışan Otonomisi:** Personelin kendi slotlarını, molalarını ve hizmet sürelerini belirleyip yönetici onayına sunabildiği esnek takvim yapısı.# Ayarla