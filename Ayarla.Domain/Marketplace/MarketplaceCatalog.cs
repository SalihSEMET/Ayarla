using System.Globalization;
using System.Text;

namespace Ayarla.Domain.Marketplace;

public sealed record CatalogItem(string Id, string Label);
public static class MarketplaceCatalog
{
    public static readonly IReadOnlyList<CatalogItem> Categories = [new("hair", "Kuaför"), new("barber", "Berber"),
        new("beauty", "Güzellik ve bakım"), new("spa", "Spa ve masaj"), new("fitness", "Spor ve fitness"),
        new("pet", "Evcil hayvan bakımı"), new("education", "Eğitim ve danışmanlık"), new("other", "Diğer")];
    public static readonly IReadOnlyList<CatalogItem> Amenities = [new("wifi", "Wi-Fi"), new("parking", "Otopark"),
        new("accessible", "Erişilebilir giriş"), new("card", "Kartla ödeme"), new("waiting", "Bekleme alanı")];
    public static string Normalize(string value)
    {
        var chars = value.Trim().ToLower(CultureInfo.GetCultureInfo("tr-TR")).Replace('ı', 'i').Normalize(NormalizationForm.FormD);
        return string.Concat(chars.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).Normalize(NormalizationForm.FormC);
    }
    public static string ResolveCategory(string value) => Categories.FirstOrDefault(x => x.Id == value || Normalize(x.Label) == Normalize(value))?.Id
        ?? Normalize(value) switch { "guzellik" or "guzellik salonu" or "bakim" => "beauty", "masaj" or "spa" => "spa", _ => "other" };
    public static bool IsCategory(string value) => Categories.Any(x => x.Id == value);
}
