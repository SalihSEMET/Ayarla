namespace Ayarla.Domain.Marketplace;

public readonly record struct BusinessOpenInterval(
    DateTimeOffset StartAtUtc,
    DateTimeOffset EndAtUtc)
{
    public bool Covers(DateTimeOffset startAtUtc, DateTimeOffset endAtUtc) =>
        StartAtUtc <= startAtUtc && EndAtUtc >= endAtUtc;
}
