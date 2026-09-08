using System.Data;
using Ayarla.Application.DTOs.Business;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class BusinessProfileManager : IBusinessProfileManager
{
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;

    public BusinessProfileManager(AppDbContext context, TimeProvider timeProvider)
    {
        _context = context;
        _timeProvider = timeProvider;
    }

    public async Task<BusinessProfileDto> GetProfileAsync()
    {
        var tenantId = _context.TenantId
            ?? throw new ForbiddenException("A tenant context is required.");
        var business = await _context.Businesses
            .AsNoTracking()
            .Where(item => item.TenantId == tenantId)
            .Select(item => new BusinessProfileDto
            {
                BusinessId = item.Id,
                BusinessName = item.Name,
                Category = item.Category,
                City = item.City,
                District = item.District,
                Neighborhood = item.Neighborhood,
                Street = item.Street,
                AddressDetail = item.AddressDetail,
                TimeZoneId = item.TimeZoneId,
                OpeningHours = item.OpeningHours
                    .OrderBy(hour => hour.DayOfWeek)
                    .Select(hour => new BusinessOpeningHourInputDto
                    {
                        DayOfWeek = hour.DayOfWeek,
                        OpensAt = hour.OpensAt,
                        ClosesAt = hour.ClosesAt,
                        IsClosed = hour.IsClosed,
                        IsOpen24Hours = hour.IsOpen24Hours
                    })
                    .ToList()
            })
            .SingleOrDefaultAsync();
        return business ?? throw new ResourceNotFoundException("Business not found.");
    }

    public async Task ReplaceOpeningHoursAsync(UpdateBusinessOpeningHoursDto request)
    {
        ValidateRequest(request);
        var tenantId = _context.TenantId
            ?? throw new ForbiddenException("A tenant context is required.");
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        await BusinessBookingLock.AcquireByTenantAsync(_context, tenantId);
        var business = await _context.Businesses
            .SingleOrDefaultAsync(item => item.TenantId == tenantId)
            ?? throw new ResourceNotFoundException("Business not found.");
        var existing = await _context.BusinessOpeningHours
            .IgnoreQueryFilters()
            .Where(item => item.BusinessId == business.Id)
            .ToDictionaryAsync(item => item.DayOfWeek);
        var changedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;

        foreach (var input in request.Days)
        {
            if (!existing.TryGetValue(input.DayOfWeek, out var openingHour))
            {
                openingHour = CreateOpeningHour(business.Id, input);
                _context.BusinessOpeningHours.Add(openingHour);
                continue;
            }

            ConfigureOpeningHour(openingHour, input, changedAtUtc);
        }

        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static void ValidateRequest(UpdateBusinessOpeningHoursDto request)
    {
        if (request.Days.Count != 7 ||
            request.Days.Select(item => item.DayOfWeek).Distinct().Count() != 7 ||
            request.Days.Any(item => !Enum.IsDefined(item.DayOfWeek)))
        {
            throw new RequestValidationException(
                "Opening hours must contain every day exactly once.");
        }

        foreach (var day in request.Days)
        {
            var closedState = day.IsClosed && !day.IsOpen24Hours &&
                              day.OpensAt is null && day.ClosesAt is null;
            var alwaysOpenState = !day.IsClosed && day.IsOpen24Hours &&
                                  day.OpensAt is null && day.ClosesAt is null;
            var regularState = !day.IsClosed && !day.IsOpen24Hours &&
                               day.OpensAt is not null && day.ClosesAt is not null &&
                               day.OpensAt != day.ClosesAt;
            if (!closedState && !alwaysOpenState && !regularState)
            {
                throw new RequestValidationException(
                    $"Opening hours for {day.DayOfWeek} are invalid.");
            }
        }
    }

    private static BusinessOpeningHour CreateOpeningHour(
        Guid businessId,
        BusinessOpeningHourInputDto input)
    {
        if (input.IsClosed)
        {
            return BusinessOpeningHour.CreateClosed(businessId, input.DayOfWeek);
        }

        if (input.IsOpen24Hours)
        {
            return BusinessOpeningHour.CreateOpen24Hours(businessId, input.DayOfWeek);
        }

        return BusinessOpeningHour.CreateOpen(
            businessId,
            input.DayOfWeek,
            input.OpensAt!.Value,
            input.ClosesAt!.Value);
    }

    private static void ConfigureOpeningHour(
        BusinessOpeningHour openingHour,
        BusinessOpeningHourInputDto input,
        DateTime changedAtUtc)
    {
        if (input.IsClosed)
        {
            openingHour.ConfigureClosed(changedAtUtc);
        }
        else if (input.IsOpen24Hours)
        {
            openingHour.ConfigureOpen24Hours(changedAtUtc);
        }
        else
        {
            openingHour.ConfigureOpen(
                input.OpensAt!.Value,
                input.ClosesAt!.Value,
                changedAtUtc);
        }
    }
}
