using Ayarla.Application.Exceptions;
using Ayarla.Infrastructure.Services;
using SkiaSharp;
using System.Text;

namespace Ayarla.Infrastructure.Tests.Marketplace;

// Deferred: native decoding and assertions run only in the user-authorized test stage.
public sealed class MarketplaceMediaSpecifications
{
    [Theory]
    [InlineData("http://example.com")]
    [InlineData("https://user:password@example.com")]
    [InlineData("https://127.0.0.1")]
    [InlineData("https://localhost")]
    [InlineData("javascript:alert(1)")]
    public void ContactLinksRejectUnsafeSchemesAndLocalTargets(string value) =>
        Assert.Throws<RequestValidationException>(() => MarketplaceManager.SafeLink(value));
    [Fact]
    public void ContactLinksAllowHttpsWithoutFetchingTheTarget()
    {
        Assert.Equal("https://example.com/profile", MarketplaceManager.SafeLink(" https://example.com/profile "));
        Assert.Null(MarketplaceManager.SafeLink(" "));
    }
    [Fact]
    public void ImagesAreBoundedAndUnsupportedBytesAreRejected()
    {
        Assert.Throws<RequestValidationException>(() => MarketplaceManager.SanitizeImage(new byte[2097153]));
        Assert.Throws<RequestValidationException>(() => MarketplaceManager.SanitizeImage(Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'></svg>")));
    }
    [Fact]
    public void RasterIsReencodedAsBoundedMetadataFreeJpeg()
    {
        using var source = SKSurface.Create(new SKImageInfo(2000, 1000));
        source.Canvas.Clear(SKColors.Green);
        using var image = source.Snapshot(); using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        var bytes = MarketplaceManager.SanitizeImage(png.ToArray());
        using var data = SKData.CreateCopy(bytes); using var decoded = SKCodec.Create(data);
        Assert.Equal(SKEncodedImageFormat.Jpeg, decoded.EncodedFormat);
        Assert.Equal(SKEncodedOrigin.TopLeft, decoded.EncodedOrigin);
        Assert.Equal(1600, decoded.Info.Width); Assert.Equal(800, decoded.Info.Height);
        Assert.InRange(bytes.Length, 1, 2097152);
    }
}
