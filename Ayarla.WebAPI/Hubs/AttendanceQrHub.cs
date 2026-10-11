using Ayarla.Application.DTOs.Attendance;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Models.Attendance;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Authorization;
using Ayarla.WebAPI.Realtime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.WebAPI.Hubs;

[Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
public sealed class AttendanceQrHub : Hub
{
    public const string QrCodeRefreshedEvent = "QrCodeRefreshed";

    private readonly AppDbContext _context;
    private readonly IAttendanceQrTokenProvider _tokenProvider;
    private readonly AttendanceQrSubscriptionRegistry _registry;

    public AttendanceQrHub(
        AppDbContext context,
        IAttendanceQrTokenProvider tokenProvider,
        AttendanceQrSubscriptionRegistry registry)
    {
        _context = context;
        _tokenProvider = tokenProvider;
        _registry = registry;
    }

    public override async Task OnConnectedAsync()
    {
        var user = Context.User ?? throw new HubException("Authentication is required.");
        var userId = user.GetRequiredUserId();
        var tenantId = user.GetRequiredTenantId();
        if (_context.TenantId != tenantId)
        {
            throw new HubException("The tenant context is invalid.");
        }

        var hasCurrentMembership = await _context.UserRoleAssignments.AnyAsync(assignment =>
            assignment.UserId == userId &&
            assignment.TenantId == tenantId &&
            assignment.Role == UserRole.BusinessOwner);
        if (!hasCurrentMembership)
        {
            throw new HubException("An active business-owner membership is required.");
        }

        var businessId = await _context.Businesses
            .Where(business => business.TenantId == tenantId)
            .Select(business => business.Id)
            .SingleAsync();
        var subscription = new AttendanceQrSubscription(tenantId, businessId, _context.DemoWorkspace?.Id);
        _registry.Add(Context.ConnectionId, subscription);
        await Groups.AddToGroupAsync(Context.ConnectionId, AttendanceQrGroups.ForTenant(tenantId, subscription.WorkspaceId));
        await Clients.Caller.SendAsync(
            QrCodeRefreshedEvent,
            CreateDto(_tokenProvider.Issue(businessId)),
            Context.ConnectionAborted);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _registry.Remove(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    private AttendanceQrCodeDto CreateDto(AttendanceQrTokenResult token) => new()
    {
        Token = token.Token,
        ExpiresAtUtc = token.ExpiresAtUtc,
        RefreshAfterSeconds = _tokenProvider.RefreshIntervalSeconds
    };
}
