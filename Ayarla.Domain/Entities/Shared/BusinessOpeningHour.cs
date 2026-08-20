using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Shared;

public sealed class BusinessOpeningHour : BaseEntity
{
    private BusinessOpeningHour()
    {
    }

    public Guid BusinessId { get; private set; }
    public Business Business { get; private set; } = null!;
    public DayOfWeek DayOfWeek { get; private set; }
    public TimeOnly? OpensAt { get; private set; }
    public TimeOnly? ClosesAt { get; private set; }
    public bool IsClosed { get; private set; }
    public bool IsOpen24Hours { get; private set; }

    public static BusinessOpeningHour CreateClosed(Guid businessId, DayOfWeek dayOfWeek)
    {
        ValidateIdentity(businessId, dayOfWeek);
        return new BusinessOpeningHour
        {
            BusinessId = businessId,
            DayOfWeek = dayOfWeek,
            IsClosed = true
        };
    }

    public static BusinessOpeningHour CreateOpen(
        Guid businessId,
        DayOfWeek dayOfWeek,
        TimeOnly opensAt,
        TimeOnly closesAt)
    {
        ValidateIdentity(businessId, dayOfWeek);
        if (opensAt == closesAt)
        {
            throw new ArgumentException("Opening and closing times cannot be equal.");
        }

        return new BusinessOpeningHour
        {
            BusinessId = businessId,
            DayOfWeek = dayOfWeek,
            OpensAt = opensAt,
            ClosesAt = closesAt
        };
    }

    public static BusinessOpeningHour CreateOpen24Hours(
        Guid businessId,
        DayOfWeek dayOfWeek)
    {
        ValidateIdentity(businessId, dayOfWeek);
        return new BusinessOpeningHour
        {
            BusinessId = businessId,
            DayOfWeek = dayOfWeek,
            IsOpen24Hours = true
        };
    }

    public void ConfigureClosed(DateTime changedAtUtc)
    {
        ValidateChangeTimestamp(changedAtUtc);
        OpensAt = null;
        ClosesAt = null;
        IsClosed = true;
        IsOpen24Hours = false;
        IsActive = true;
        UpdatedAt = changedAtUtc;
    }

    public void ConfigureOpen(
        TimeOnly opensAt,
        TimeOnly closesAt,
        DateTime changedAtUtc)
    {
        ValidateChangeTimestamp(changedAtUtc);
        if (opensAt == closesAt)
        {
            throw new ArgumentException("Opening and closing times cannot be equal.");
        }

        OpensAt = opensAt;
        ClosesAt = closesAt;
        IsClosed = false;
        IsOpen24Hours = false;
        IsActive = true;
        UpdatedAt = changedAtUtc;
    }

    public void ConfigureOpen24Hours(DateTime changedAtUtc)
    {
        ValidateChangeTimestamp(changedAtUtc);
        OpensAt = null;
        ClosesAt = null;
        IsClosed = false;
        IsOpen24Hours = true;
        IsActive = true;
        UpdatedAt = changedAtUtc;
    }

    private static void ValidateIdentity(Guid businessId, DayOfWeek dayOfWeek)
    {
        if (businessId == Guid.Empty)
        {
            throw new ArgumentException("Business ID is required.", nameof(businessId));
        }

        if (!Enum.IsDefined(dayOfWeek))
        {
            throw new ArgumentOutOfRangeException(nameof(dayOfWeek));
        }
    }

    private static void ValidateChangeTimestamp(DateTime changedAtUtc)
    {
        if (changedAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Change timestamp must use UTC.", nameof(changedAtUtc));
        }
    }
}
