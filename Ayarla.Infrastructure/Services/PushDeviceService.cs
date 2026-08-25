using Ayarla.Application.DTOs.Notifications;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class PushDeviceService : IPushDeviceService
{
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;

    public PushDeviceService(AppDbContext context, TimeProvider timeProvider)
    {
        _context = context;
        _timeProvider = timeProvider;
    }

    public async Task RegisterAsync(
        Guid userId,
        RegisterPushDeviceDto request,
        CancellationToken cancellationToken = default)
    {
        if (!await _context.Users.AnyAsync(user => user.Id == userId, cancellationToken))
        {
            throw new UnauthorizedAccessException("An active user is required.");
        }

        var token = request.ExpoPushToken.Trim();
        var installationId = request.DeviceInstallationId.Trim();
        var matching = await _context.DevicePushTokens
            .IgnoreQueryFilters()
            .Where(item =>
                item.ExpoPushToken == token ||
                (item.UserId == userId && item.DeviceInstallationId == installationId))
            .ToListAsync(cancellationToken);
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        foreach (var stale in matching.Where(item =>
            item.ExpoPushToken != token && item.IsActive))
        {
            stale.Deactivate(nowUtc);
        }

        var registration = matching.FirstOrDefault(item => item.ExpoPushToken == token);
        if (registration is null)
        {
            registration = DevicePushToken.Register(
                userId,
                token,
                installationId,
                request.Platform,
                nowUtc);
            _context.DevicePushTokens.Add(registration);
        }
        else
        {
            registration.Refresh(userId, installationId, request.Platform, nowUtc);
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task UnregisterAsync(
        Guid userId,
        string deviceInstallationId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(deviceInstallationId))
        {
            throw new ArgumentException(
                "Device installation ID is required.",
                nameof(deviceInstallationId));
        }

        var registrations = await _context.DevicePushTokens
            .Where(item =>
                item.UserId == userId &&
                item.DeviceInstallationId == deviceInstallationId.Trim())
            .ToListAsync(cancellationToken);
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        foreach (var registration in registrations)
        {
            registration.Deactivate(nowUtc);
        }

        await _context.SaveChangesAsync(cancellationToken);
    }
}
