using Ayarla.Domain.Marketplace;

namespace Ayarla.Domain.Tests.Operations;

// Deferred specifications: not executed during step 9 development.
public sealed class MarketplaceCatalogTests
{
    [Theory]
    [InlineData("  KUAFÖR ", "hair")]
    [InlineData("Guzellik", "beauty")]
    [InlineData("Evcil hayvan bakımı", "pet")]
    [InlineData("custom legacy label", "other")]
    public void LegacyCategoriesMapWithoutCreatingUncontrolledCatalogEntries(string label, string expected) =>
        Assert.Equal(expected, MarketplaceCatalog.ResolveCategory(label));
    [Fact]
    public void CatalogHasStableUniqueIdsAndTurkishNormalization()
    {
        Assert.Equal(8, MarketplaceCatalog.Categories.Select(x => x.Id).Distinct().Count());
        Assert.Equal("izmir guzel bakim", MarketplaceCatalog.Normalize(" İZMİR Güzel BAKIM "));
        Assert.False(MarketplaceCatalog.IsCategory("arbitrary category"));
        Assert.True(MarketplaceCatalog.IsCategory("hair"));
    }
}
