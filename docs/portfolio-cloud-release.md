# Portföy bulut yayını — paket 4 devam kaydı

## Durum — 2026-10-11

**Foundation deployment başlatıldı; API/frontend deployment veya public yayın yok.** Çalışma branch'i
`codex/portfolio-cloud-release`; başlangıç main `3b54e9c`.
Yerel `localhost\SQLEXPRESS/Ayarla` DB'sine bağlantı açılmadı; bütün yerel
veriler ve özel BACPAC aynen korunuyor. Yerel API/frontend kapalıdır.

Kullanıcının bu pakette verdiği ek onaylar:

- Yalnız ayrı bulut kopyasında iki ziyaretçi, giriş/rol değiştirme, veri
  işlemleri ve restart kabul kontrolleri.
- Yalnız API kodunu içeren Linux image'ını `ghcr.io/SalihSEMET` altında
  herkese açık yayımlama. DB/export/özel ayarlar image'a veya GitHub'a yüklenmez.
- West Europe yerine **Sweden Central** kullanma. Öğrenci bölge politikası
  değiştirilmez, spending limit kaldırılmaz.

## Doğrulanan hesaplar / altyapı önkoşulları

- Azure CLI 2.91.0 resmi ZIP, GitHub CLI 2.102.0 checksum doğrulamalı release
  ve Vercel CLI 63.1.2 yalnız ignored `artifacts/tools` altında.
  Kimlik bilgileri ayrı ignored `artifacts/cloud-auth` veya CLI'nin güvenli
  işletim sistemi store'unda; tokenlar çıktı/komut parametresi/Git'e alınmadı.
- Azure subscription: **Azure for Students**, Enabled, spending limit **On**.
  Portal Education: **100/100 USD**, son tarih **11 Ekim 2027**; görülen kullanım 0.
- Subscription'ın allowed regions politikası: Austria East, Switzerland North,
  Italy North, Denmark East, Sweden Central. West Europe yasak olduğundan
  template location varsayılanı ve allowed list Sweden Central oldu.
- Sweden Central: Container Apps managed environment/container app bölge
  metadata'sında mevcut; SQL Basic subscription capabilities **Available**,
  **5 DTU / 2 GB**. SKU varlığı gerçek allocation/başarılı deployment garantisi değildir.
- Retail Prices API: SQL Database Single Basic, SKU B, Sweden Central,
  **0,161 USD/gün** (30 gün: 4,83 USD), yalnız DB. API/Files/ağ ayrıca olabilir.
- `Microsoft.Sql`, `Microsoft.App`, `Microsoft.Storage` ve
  `Microsoft.OperationalInsights` provider kayıtları başlatıldı. Provider
  kaydı Log Analytics kaynağı oluşturmaz; log storage kapalı tutulur.
- GitHub: **SalihSEMET/Ayarla private**, kullanıcının ADMIN erişimi, Actions açık.
- Vercel CLI: **salihsemet**, kişisel **Salih's projects / Hobby** scope doğrulandı;
  proje listesi boş. Default tarayıcıda device onayı başarılı; aynı kodu ikinci
  kez girince verilen hata girişin başarısız olduğunu göstermez.

## Linux image derleme hazırlığı

`portfolio-api-image.yml` yalnız manuel `workflow_dispatch`, yalnız bu repo/main,
15 dakika timeout, `contents:read` ve job'a özel `packages:write` kullanır.
Checkout SHA resmî `v7.0.1` tag'iyle doğrulandı; checkout credential kalıcı değildir.
Sparse source + `.dockerignore` export, auth ve frontend dosyalarını build
context'ten dışlar. İşlem uygulama/DB başlatmaz ve genel test suite'i çalıştırmaz.
Timezone, non-root UID ve Linux native Skia dependency kontrolü ayrı yapılır.
GHCR token yalnız push adımında environment/password-stdin ile kullanılır.
Çıkan image mutable `latest` ile değil gerçek `@sha256` digest ile deploy edilecek.
Yeni GHCR paketinin varsayılan private erişimi otomatik public varsayılmaz;
onaylı public visibility ayrıca doğrulanmalıdır.

GitHub billing usage endpoint mevcut token scope'uyla okunamadı; kapsam
kendiliğinden genişletilmedi. Ücretli Actions planı/budget değişikliği yapılmaz.
Son main CI kaydında backend build/test ve SQL integration başarılı görünürken
**client dependency audit başarısız**: 10 high ve 1 critical raporlandı.
Bu mevcut logların salt-okunur bulgusudur; yeni test çalıştırılmadı. Public
yayından önce gerçek dependency yolları/exposure değerlendirilmelidir.

## Sıradaki kapılar

Yeni ve boş `rg-ayarla-portfolio-20261011` grubu Sweden Central'da oluşturuldu.
İlk ARM what-if, `appLogsConfiguration.destination` için string `none` değerini
reddetti; bu noktada grubun kaynak listesi hâlâ boştur. Resmî Azure CLI 2.91.0
[kaynağı](https://github.com/Azure/azure-cli/blob/azure-cli-2.91.0/src/azure-cli/azure/cli/command_modules/containerapp/containerapp_env_decorator.py)
bu seçeneği JSON `null` olarak gönderdiğinden template aynı biçime düzeltildi;
ücretli Log Analytics servisi eklenmedi. Düzeltilmiş ARM what-if **Succeeded**:
yalnız bu yeni grup içinde yedi **Create**, Modify/Delete yok. Dört provider
**Registered**. Bicep compile, workflow YAML ve PowerShell AST parse başarılıdır.

`prepare-portfolio-cloud.ps1` yalnız yeni ignored recovery/parametre/PFX dosyaları
üretir; Azure/SQL/server işlemi çalıştırmaz. CSPRNG sırlar ve RSA 3072 PFX bir kez
üretildi. Klasör ACL'si yalnız mevcut kullanıcı, SYSTEM ve Administrators;
recovery dosyaları normal commit/build context'e girmez. Devam ederken aynı
`artifacts/portfolio-release/20261011T182446Z-e864704c` dosyalarını kullan;
restart/redeploy için yeni certificate/signing keys üretme.

1. Provider registration tamamlanması, yeni isimler, ARM validation/what-if ve
   student limit/region/SKU doğrulaması; yalnız yeni kaynaklar.
2. Onaylı manuel image build/push; digest ve public anonymous pull doğrulaması.
3. Yeni `AyarlaPortfolio` hedefe özel BACPAC import ve visitor schema/runtime
   principal kurulumu; local DB'ye hiçbir komut yok.
4. Gerçek ACA gateway peer/trusted proxy CIDR, outbound SQL IP'leri, private
   kalıcı Files key ring ve secret ayarları. Restricted ingress korunur.
5. Ayrı Hobby proje, protected staged production build, exact CORS origin;
   private/export dosyaları Vercel'e gönderilmez.
6. Onaylı bulut kabulü ve baseline korunması. Sonra kullanıcı kontrolü ve
   **ayrı public release onayı**. Şu an public API yazma erişimi açılmaz.
