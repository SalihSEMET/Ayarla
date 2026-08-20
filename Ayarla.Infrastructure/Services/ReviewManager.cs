using Ayarla.Application.DTOs.Review;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class ReviewManager : IReviewManager
{
    private readonly AppDbContext _context;

    public ReviewManager(AppDbContext context)
    {
        _context = context;
    }

    public async Task<bool> CreateReviewAsync(Guid customerId, CreateReviewDto request)
    {
        if (request.Rating is < 1 or > 5)
        {
            throw new ArgumentOutOfRangeException(nameof(request.Rating), "Rating must be between 1 and 5.");
        }

        var appointment = await _context.Appointments
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(item =>
                item.TenantId == request.TenantId &&
                item.Id == request.AppointmentId &&
                item.CustomerId == customerId &&
                item.Status == AppointmentStatus.Completed)
            ?? throw new InvalidOperationException(
                "A completed appointment belonging to this customer is required.");

        var alreadyReviewed = await _context.Reviews
            .IgnoreQueryFilters()
            .AnyAsync(review =>
                review.TenantId == request.TenantId &&
                review.AppointmentId == request.AppointmentId);
        if (alreadyReviewed)
        {
            throw new InvalidOperationException("This appointment has already been reviewed.");
        }

        _context.Reviews.Add(new Review
        {
            TenantId = request.TenantId,
            AppointmentId = appointment.Id,
            CustomerId = customerId,
            EmployeeId = appointment.EmployeeId,
            Rating = request.Rating,
            Comment = request.Comment?.Trim()
        });
        await _context.SaveChangesAsync();

        var averageRating = await _context.Reviews
            .IgnoreQueryFilters()
            .Where(review => review.TenantId == request.TenantId && review.IsActive)
            .AverageAsync(review => (double)review.Rating);
        var reviewCount = await _context.Reviews
            .IgnoreQueryFilters()
            .CountAsync(review => review.TenantId == request.TenantId && review.IsActive);
        var business = await _context.Businesses.SingleAsync(item => item.TenantId == request.TenantId);
        business.AverageRating = averageRating;
        business.ReviewCount = reviewCount;
        business.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return true;
    }

    public Task<List<ReviewDto>> GetTenantReviewsAsync(Guid tenantId) =>
        _context.Reviews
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
