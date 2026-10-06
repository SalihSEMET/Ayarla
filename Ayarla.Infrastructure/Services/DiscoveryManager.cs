using Ayarla.Application.DTOs.Common;
using Ayarla.Application.DTOs.Discovery;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Ayarla.Domain.Marketplace;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Ayarla.Infrastructure.Services;

public sealed class DiscoveryManager : IDiscoveryManager
{
    private const double DefaultRadiusKilometers = 25;

    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;

    public DiscoveryManager(AppDbContext context, TimeProvider timeProvider)
    {
        _context = context;
        _timeProvider = timeProvider;
    }

    public async Task<PagedResultDto<PublicBusinessDto>> SearchBusinessesAsync(
        BusinessSearchRequestDto request)
    {
        ValidateSearchRequest(request);
        var origin = CreateOrigin(request.Latitude, request.Longitude);
        double? radiusKilometers = origin is null
            ? null
            : request.RadiusKilometers ?? DefaultRadiusKilometers;
        var query = ApplyFilters(_context.Businesses.AsNoTracking().Where(x => x.VerificationStatus == BusinessVerificationStatus.Verified && x.Owner.IsActive && !x.Owner.IsTrustSuspended), request, origin, radiusKilometers);
        var candidateQuery = ProjectCandidates(query, origin);
        var atUtc = _timeProvider.GetUtcNow();

        if (request.OpenNow)
        {
            var candidates = await candidateQuery.ToListAsync();
            var openingHours = await GetOpeningHoursAsync(candidates.Select(item => item.BusinessId));
            var openCandidates = candidates
                .Where(candidate => IsOpenAt(
                    candidate.TimeZoneId,
                    openingHours.GetValueOrDefault(candidate.BusinessId) ?? [],
                    atUtc))
                .ToList();
            var totalCount = openCandidates.Count;
            var pageItems = OrderCandidates(openCandidates, request.Sort, origin is not null)
                .Skip((request.Page - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(candidate => ToDto(candidate, isOpenNow: true))
                .ToList();

            return CreatePage(pageItems, request, totalCount);
        }

        var count = await candidateQuery.CountAsync();
        var candidatesOnPage = await OrderCandidates(candidateQuery, request.Sort, origin is not null)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync();
        var hoursOnPage = await GetOpeningHoursAsync(candidatesOnPage.Select(item => item.BusinessId));
        var items = candidatesOnPage
            .Select(candidate => ToDto(
                candidate,
                IsOpenAt(
                    candidate.TimeZoneId,
                    hoursOnPage.GetValueOrDefault(candidate.BusinessId) ?? [],
                    atUtc)))
            .ToList();
        return CreatePage(items, request, count);
    }

    public async Task<PublicBusinessDetailDto> GetBusinessDetailAsync(Guid businessId)
    {
        if (businessId == Guid.Empty)
        {
            throw new RequestValidationException("Business ID is required.");
        }

        var business = await _context.Businesses
            .AsNoTracking()
            .Where(item => item.Id == businessId && item.VerificationStatus == BusinessVerificationStatus.Verified && item.Owner.IsActive && !item.Owner.IsTrustSuspended)
            .Select(item => new BusinessDetailCandidate
            {
                BusinessId = item.Id,
                TenantId = item.TenantId,
                BusinessName = item.Name,
                Category = item.Category,
                City = item.City,
                District = item.District,
                Neighborhood = item.Neighborhood,
                Street = item.Street,
                AddressDetail = item.AddressDetail,
                TimeZoneId = item.TimeZoneId,
                LogoUrl = item.LogoUrl,
                Location = item.Location,
                AverageRating = item.AverageRating,
                ReviewCount = item.ReviewCount
            })
            .SingleOrDefaultAsync()
            ?? throw new ResourceNotFoundException("Business not found.");
        var openingHours = await _context.BusinessOpeningHours
            .AsNoTracking()
            .Where(item => item.BusinessId == business.BusinessId)
            .OrderBy(item => item.DayOfWeek)
            .ToListAsync();
        var employees = await _context.Employees
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(employee => employee.TenantId == business.TenantId && employee.IsActive)
            .OrderBy(employee => employee.User.FirstName)
            .ThenBy(employee => employee.User.LastName)
            .Select(employee => new PublicEmployeeDto
            {
                Id = employee.Id,
                FirstName = employee.User.FirstName,
                LastName = employee.User.LastName,
                Title = employee.Title
            })
            .ToListAsync();
        var services = await _context.EmployeeServices
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(service =>
                service.TenantId == business.TenantId &&
                service.IsActive &&
                service.ApprovalStatus == ServiceApprovalStatus.Approved)
            .OrderBy(service => service.EmployeeId)
            .ThenBy(service => service.ServiceName)
            .Select(service => new PublicServiceDto
            {
                Id = service.Id,
                EmployeeId = service.EmployeeId,
                ServiceName = service.ServiceName,
                DurationInMinutes = service.DurationInMinutes!.Value,
                BufferInMinutes = service.BufferInMinutes!.Value,
                Price = service.Price!.Value
            })
            .ToListAsync();
        var queuedServiceIds = await _context.EmployeeQueuePolicies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(policy => policy.TenantId == business.TenantId && policy.IsActive)
            .Select(policy => policy.EmployeeServiceId)
            .ToListAsync();
        var queuedServices = queuedServiceIds.ToHashSet();
        foreach (var service in services)
        {
            service.QueueEnabled = queuedServices.Contains(service.Id);
        }
        var servicesByEmployee = services
            .GroupBy(service => service.EmployeeId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<PublicServiceDto>)group.ToList());
        foreach (var employee in employees)
        {
            employee.Services = servicesByEmployee.GetValueOrDefault(employee.Id) ?? [];
        }

        var hoursByDay = openingHours.ToDictionary(item => item.DayOfWeek);
        var publicHours = Enum.GetValues<DayOfWeek>()
            .Select(day => hoursByDay.TryGetValue(day, out var hours)
                ? ToDto(hours)
                : new PublicBusinessOpeningHourDto
                {
                    DayOfWeek = day,
                    IsClosed = true
                })
            .ToList();

        return new PublicBusinessDetailDto
        {
            BusinessId = business.BusinessId,
            BusinessName = business.BusinessName,
            Category = business.Category,
            City = business.City,
            District = business.District,
            Neighborhood = business.Neighborhood,
            Street = business.Street,
            AddressDetail = business.AddressDetail,
            TimeZoneId = business.TimeZoneId,
            LogoUrl = business.LogoUrl,
            Latitude = business.Location.Y,
            Longitude = business.Location.X,
            AverageRating = business.AverageRating,
            ReviewCount = business.ReviewCount,
            IsOpenNow = IsOpenAt(business.TimeZoneId, openingHours, _timeProvider.GetUtcNow()),
            OpeningHours = publicHours,
            Employees = employees
        };
    }

    private static IQueryable<Business> ApplyFilters(
        IQueryable<Business> query,
        BusinessSearchRequestDto request,
        Point? origin,
        double? radiusKilometers)
    {
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim();
            query = query.Where(business =>
                business.Name.Contains(search) ||
                business.Category.Contains(search) ||
                business.Neighborhood.Contains(search));
        }

        if (!string.IsNullOrWhiteSpace(request.Category))
        {
            var category = request.Category.Trim();
            query = query.Where(business => business.Category == category);
        }

        if (!string.IsNullOrWhiteSpace(request.City))
        {
            var city = request.City.Trim();
            query = query.Where(business => business.City == city);
        }

        if (!string.IsNullOrWhiteSpace(request.District))
        {
            var district = request.District.Trim();
            query = query.Where(business => business.District == district);
        }

        if (origin is not null && radiusKilometers.HasValue)
        {
            var radiusMeters = radiusKilometers.Value * 1000;
            query = query.Where(business => business.Location.Distance(origin) <= radiusMeters);
        }

        return query;
    }

    private static IQueryable<BusinessCandidate> ProjectCandidates(
        IQueryable<Business> query,
        Point? origin)
    {
        if (origin is null)
        {
            return query.Select(business => new BusinessCandidate
            {
                BusinessId = business.Id,
                BusinessName = business.Name,
                Category = business.Category,
                City = business.City,
                District = business.District,
                Neighborhood = business.Neighborhood,
                LogoUrl = business.LogoUrl,
                TimeZoneId = business.TimeZoneId,
                Location = business.Location,
                AverageRating = business.AverageRating,
                ReviewCount = business.ReviewCount
            });
        }

        return query.Select(business => new BusinessCandidate
        {
            BusinessId = business.Id,
            BusinessName = business.Name,
            Category = business.Category,
            City = business.City,
            District = business.District,
            Neighborhood = business.Neighborhood,
            LogoUrl = business.LogoUrl,
            TimeZoneId = business.TimeZoneId,
            Location = business.Location,
            AverageRating = business.AverageRating,
            ReviewCount = business.ReviewCount,
            DistanceMeters = business.Location.Distance(origin)
        });
    }

    private async Task<Dictionary<Guid, IReadOnlyList<BusinessOpeningHour>>> GetOpeningHoursAsync(
        IEnumerable<Guid> businessIds)
    {
        var ids = businessIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return [];
        }

        var openingHours = await _context.BusinessOpeningHours
            .AsNoTracking()
            .Where(item => ids.Contains(item.BusinessId))
            .OrderBy(item => item.DayOfWeek)
            .ToListAsync();
        return openingHours
            .GroupBy(item => item.BusinessId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<BusinessOpeningHour>)group.ToList());
    }

    private static IOrderedQueryable<BusinessCandidate> OrderCandidates(
        IQueryable<BusinessCandidate> query,
        BusinessSortOption sort,
        bool hasOrigin) =>
        (sort, hasOrigin) switch
        {
            (BusinessSortOption.Distance, true) or (BusinessSortOption.Recommended, true) =>
                query.OrderBy(item => item.DistanceMeters)
                    .ThenByDescending(item => item.AverageRating)
                    .ThenBy(item => item.BusinessName)
                    .ThenBy(item => item.BusinessId),
            (BusinessSortOption.Name, _) =>
                query.OrderBy(item => item.BusinessName)
                    .ThenBy(item => item.BusinessId),
            _ => query.OrderByDescending(item => item.AverageRating)
                .ThenByDescending(item => item.ReviewCount)
                .ThenBy(item => item.BusinessName)
                .ThenBy(item => item.BusinessId)
        };

    private static IOrderedEnumerable<BusinessCandidate> OrderCandidates(
        IEnumerable<BusinessCandidate> candidates,
        BusinessSortOption sort,
        bool hasOrigin) =>
        (sort, hasOrigin) switch
        {
            (BusinessSortOption.Distance, true) or (BusinessSortOption.Recommended, true) =>
                candidates.OrderBy(item => item.DistanceMeters)
                    .ThenByDescending(item => item.AverageRating)
                    .ThenBy(item => item.BusinessName)
                    .ThenBy(item => item.BusinessId),
            (BusinessSortOption.Name, _) =>
                candidates.OrderBy(item => item.BusinessName)
                    .ThenBy(item => item.BusinessId),
            _ => candidates.OrderByDescending(item => item.AverageRating)
                .ThenByDescending(item => item.ReviewCount)
                .ThenBy(item => item.BusinessName)
                .ThenBy(item => item.BusinessId)
        };

    private static bool IsOpenAt(
        string timeZoneId,
        IReadOnlyList<BusinessOpeningHour> openingHours,
        DateTimeOffset atUtc)
    {
        TimeZoneInfo timeZone;
        try
        {
            timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }

        return BusinessHoursEvaluator.IsOpenAt(openingHours, atUtc, timeZone);
    }

    private static PublicBusinessDto ToDto(BusinessCandidate candidate, bool isOpenNow) => new()
    {
        BusinessId = candidate.BusinessId,
        BusinessName = candidate.BusinessName,
        Category = candidate.Category,
        City = candidate.City,
        District = candidate.District,
        Neighborhood = candidate.Neighborhood,
        LogoUrl = candidate.LogoUrl,
        Latitude = candidate.Location.Y,
        Longitude = candidate.Location.X,
        AverageRating = candidate.AverageRating,
        ReviewCount = candidate.ReviewCount,
        DistanceKilometers = candidate.DistanceMeters.HasValue
            ? Math.Round(candidate.DistanceMeters.Value / 1000, 2)
            : null,
        IsOpenNow = isOpenNow
    };

    private static PublicBusinessOpeningHourDto ToDto(BusinessOpeningHour openingHour) => new()
    {
        DayOfWeek = openingHour.DayOfWeek,
        OpensAt = openingHour.OpensAt,
        ClosesAt = openingHour.ClosesAt,
        IsClosed = openingHour.IsClosed,
        IsOpen24Hours = openingHour.IsOpen24Hours
    };

    private static PagedResultDto<PublicBusinessDto> CreatePage(
        IReadOnlyList<PublicBusinessDto> items,
        BusinessSearchRequestDto request,
        int totalCount) => new()
    {
        Items = items,
        Page = request.Page,
        PageSize = request.PageSize,
        TotalCount = totalCount
    };

    private static Point? CreateOrigin(double? latitude, double? longitude) =>
        latitude.HasValue && longitude.HasValue
            ? new Point(longitude.Value, latitude.Value) { SRID = 4326 }
            : null;

    private static void ValidateSearchRequest(BusinessSearchRequestDto request)
    {
        var hasLatitude = request.Latitude.HasValue;
        var hasLongitude = request.Longitude.HasValue;
        if (hasLatitude != hasLongitude)
        {
            throw new RequestValidationException(
                "Latitude and longitude must be supplied together.");
        }

        if (hasLatitude &&
            (!double.IsFinite(request.Latitude!.Value) || request.Latitude is < -90 or > 90 ||
             !double.IsFinite(request.Longitude!.Value) || request.Longitude is < -180 or > 180))
        {
            throw new RequestValidationException("Coordinates are invalid.");
        }

        if (request.RadiusKilometers.HasValue && !hasLatitude)
        {
            throw new RequestValidationException("A radius requires latitude and longitude.");
        }

        if (request.RadiusKilometers is <= 0 or > 100)
        {
            throw new RequestValidationException(
                "Radius must be between 0.1 and 100 kilometers.");
        }

        if (!Enum.IsDefined(request.Sort))
        {
            throw new RequestValidationException("Sort option is invalid.");
        }

        if (request.Sort == BusinessSortOption.Distance && !hasLatitude)
        {
            throw new RequestValidationException(
                "Distance sorting requires latitude and longitude.");
        }

        if (request.OpenNow && !hasLatitude && string.IsNullOrWhiteSpace(request.City))
        {
            throw new RequestValidationException(
                "Open-now searches require coordinates or a city filter.");
        }

        if (request.Page < 1 || request.PageSize is < 1 or > 50)
        {
            throw new RequestValidationException("Pagination values are invalid.");
        }
    }

    private sealed class BusinessCandidate
    {
        public Guid BusinessId { get; init; }
        public string BusinessName { get; init; } = string.Empty;
        public string Category { get; init; } = string.Empty;
        public string City { get; init; } = string.Empty;
        public string District { get; init; } = string.Empty;
        public string Neighborhood { get; init; } = string.Empty;
        public string? LogoUrl { get; init; }
        public string TimeZoneId { get; init; } = string.Empty;
        public Point Location { get; init; } = null!;
        public double AverageRating { get; init; }
        public int ReviewCount { get; init; }
        public double? DistanceMeters { get; init; }
    }

    private sealed class BusinessDetailCandidate
    {
        public Guid BusinessId { get; init; }
        public Guid TenantId { get; init; }
        public string BusinessName { get; init; } = string.Empty;
        public string Category { get; init; } = string.Empty;
        public string City { get; init; } = string.Empty;
        public string District { get; init; } = string.Empty;
        public string Neighborhood { get; init; } = string.Empty;
        public string Street { get; init; } = string.Empty;
        public string AddressDetail { get; init; } = string.Empty;
        public string TimeZoneId { get; init; } = string.Empty;
        public string? LogoUrl { get; init; }
        public Point Location { get; init; } = null!;
        public double AverageRating { get; init; }
        public int ReviewCount { get; init; }
    }
}
