// Only an explicit capacity response means that all eight leases are occupied.
export function demoStartupFailureMessage(status: number, code: unknown): string {
  if (status === 503 && code === 'demo-capacity') return 'Demo şu an dolu (en fazla 8 ziyaret). Kullanılmayan alanlar boşaldığında tekrar deneyebilirsin.';
  if (status === 503 && code === 'demo-pool-preparing') return 'Demo alanları arka planda hazırlanıyor. Kısa süre sonra tekrar deneyebilirsin.';
  if (status === 503) return 'Demo sunucusu şu an geçici olarak kullanılamıyor. Bu uyarı ziyaretçi sayısının dolduğu anlamına gelmez.';
  if (status === 429) return 'Çok fazla ziyaret isteği. Bir dakika sonra tekrar dene.';
  if (status >= 500) return 'Demo sunucusunda bir sorun oluştu. Biraz sonra tekrar deneyebilirsin.';
  return 'Demo başlatılamadı. Sunucu ile demo yapılandırmasının eşleştiğini kontrol et.';
}
