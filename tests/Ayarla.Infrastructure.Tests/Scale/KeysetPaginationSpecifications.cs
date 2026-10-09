using Ayarla.Application.DTOs.Common;
using Ayarla.Application.Exceptions;
using Ayarla.Infrastructure.Services;

namespace Ayarla.Infrastructure.Tests.Scale;

public sealed class KeysetPaginationSpecifications
{
    [Fact]
    public void CursorRoundTripPreservesTimestampTieBreakerAndScope()
    {
        var at = new DateTime(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc).AddTicks(123);
        var id = Guid.NewGuid();
        var cursor = KeysetPagination.Encode(at, id, "tenant-a");
        var parsed = KeysetPagination.Decode(new() { Cursor = cursor }, "tenant-a");
        Assert.Equal(at, parsed!.AtUtc); Assert.Equal(id, parsed.Id);
        Assert.Throws<RequestValidationException>(() => KeysetPagination.Decode(new() { Cursor = cursor }, "tenant-b"));
    }

    [Theory]
    [InlineData(0, null)] [InlineData(101, null)] [InlineData(30, "garbage")]
    [InlineData(30, "")] [InlineData(30, "AAAA")]
    public void InvalidCursorOrSizeIsRejected(int size, string? cursor) => Assert.Throws<RequestValidationException>(
        () => KeysetPagination.Decode(new() { PageSize = size, Cursor = cursor }, "scope"));

    [Fact]
    public void LookaheadIsNotReturnedAndLastReturnedItemCreatesTheNextCursor()
    {
        var at = DateTime.UtcNow;
        var rows = Enumerable.Range(1, 3).Select(i => (At: at.AddSeconds(-i), Id: Guid.NewGuid())).ToArray();
        var page = KeysetPagination.Page(rows, new() { PageSize = 2 }, "reviews", r => r.At, r => r.Id);
        Assert.Equal(2, page.Items.Count); Assert.True(page.HasMore);
        var next = KeysetPagination.Decode(new() { Cursor = page.NextCursor }, "reviews");
        Assert.Equal(rows[1].Id, next!.Id); Assert.Equal(rows[1].At, next.AtUtc);
        Assert.Null(KeysetPagination.Page(rows[..2], new() { PageSize = 2 }, "reviews", r => r.At, r => r.Id).NextCursor);
    }
}
