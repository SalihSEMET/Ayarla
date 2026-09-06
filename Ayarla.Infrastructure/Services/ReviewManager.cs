using System.Data;
using Ayarla.Application.DTOs.Review;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Models.Auditing;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class ReviewManager : IReviewManager
{
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly ISecurityAuditWriter _auditWriter;

    public ReviewManager(
        AppDbContext context,
        TimeProvider timeProvider,
        ISecurityAuditWriter auditWriter)
    {
        _context = context;
        _timeProvider = timeProvider;
        _auditWriter = auditWriter;
    }

    public async Task<bool> CreateReviewAsync(Guid customerId, CreateReviewDto request)
    {
        if (customerId == Guid.Empty)
        {
            throw new RequestValidationException("Customer ID is required.");
        }

        if (request.BusinessId == Guid.Empty)
        {
            throw new RequestValidationException("Business ID is required.");
        }

        if (request.Rating is < 1 or > 5)
        {
            throw new RequestValidationException("Rating must be between 1 and 5.");
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        var changedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var lockedBusinesses = await _context.Businesses
            .Where(business => business.Id == request.BusinessId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                business => business.ReviewCount,
                business => business.ReviewCount));
        if (lockedBusinesses != 1)
        {
            throw new ResourceNotFoundException("Business not found.");
        }

        var tenantId = await _context.Businesses
            .AsNoTracking()
            .Where(business => business.Id == request.BusinessId)
            .Select(business => business.TenantId)
            .SingleAsync();
        var appointment = await _context.Appointments
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(item =>
                item.TenantId == tenantId &&
                item.Id == request.AppointmentId)
            ?? throw new ResourceNotFoundException("Appointment not found.");
        if (appointment.CustomerId != customerId)
        {
            throw new ForbiddenException("You cannot review this appointment.");
        }

        if (appointment.Status != AppointmentStatus.Completed)
        {
            throw new ConflictException("Only a completed appointment can be reviewed.");
        }

        var hasPrivilegedTenantMembership = await _context.UserRoleAssignments
            .IgnoreQueryFilters()
            .AnyAsync(assignment =>
                assignment.IsActive &&
                assignment.UserId == customerId &&
                assignment.TenantId == tenantId &&
                (assignment.Role == UserRole.BusinessOwner ||
                 assignment.Role == UserRole.Employee));
        if (hasPrivilegedTenantMembership)
        {
            await _auditWriter.WriteAsync(new SecurityAuditWriteRequest(
                tenantId,
                SecurityAuditEventType.ReviewRejectedForPrivilegedTenantActor,
                customerId,
                "Appointment",
                appointment.Id,
                "privileged_tenant_actor",
                "Review creation was rejected because the actor has an active privileged membership in the appointment tenant.",
                changedAtUtc));
            await transaction.CommitAsync();
            throw new ForbiddenException(
                "Owners and employees cannot review appointments at their own business.");
        }

        var alreadyReviewed = await _context.Reviews
            .IgnoreQueryFilters()
            .AnyAsync(review =>
                review.TenantId == tenantId &&
                review.AppointmentId == request.AppointmentId);
        if (alreadyReviewed)
        {
            throw new ConflictException("This appointment has already been reviewed.");
        }

        _context.Reviews.Add(new Review
        {
            TenantId = tenantId,
            AppointmentId = appointment.Id,
            CustomerId = customerId,
            EmployeeId = appointment.EmployeeId,
            Rating = request.Rating,
            Comment = request.Comment?.Trim()
        });
        await _context.SaveChangesAsync();

        var ratingSummary = await _context.Reviews
            .IgnoreQueryFilters()
            .Where(review => review.TenantId == tenantId && review.IsActive)
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Average = group.Average(review => (double)review.Rating),
                Count = group.Count()
            })
            .SingleAsync();
        await _context.Businesses
            .Where(business => business.Id == request.BusinessId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(business => business.AverageRating, ratingSummary.Average)
                .SetProperty(business => business.ReviewCount, ratingSummary.Count)
                .SetProperty(business => business.UpdatedAt, changedAtUtc));
        await transaction.CommitAsync();
        return true;
    }

    public async Task<List<ReviewDto>> GetBusinessReviewsAsync(Guid businessId)
    {
        if (businessId == Guid.Empty)
        {
            throw new RequestValidationException("Business ID is required.");
        }

        var tenantId = await _context.Businesses
            .AsNoTracking()
            .Where(business => business.Id == businessId)
            .Select(business => (Guid?)business.TenantId)
            .SingleOrDefaultAsync()
            ?? throw new ResourceNotFoundException("Business not found.");
        return await _context.Reviews
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(review => review.TenantId == tenantId && review.IsActive)
            .OrderByDescending(review => review.CreatedAt)
            .Select(review => new ReviewDto
            {
                Id = review.Id,
                CustomerName = review.Customer.FirstName + " " + review.Customer.LastName,
                Rating = review.Rating,
                Comment = review.Comment,
                CreatedAt = review.CreatedAt
            })
            .ToListAsync();
    }
}
