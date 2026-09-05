using Ayarla.Application.DTOs.Business;
using Ayarla.Application.DTOs.Discovery;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Models.Chat;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Tests.Services;

public sealed class RequestExceptionMappingTests
{
    [Fact]
    public async Task Chat_request_guards_use_request_validation()
    {
        await using var context = CreateContext();
        var manager = new ChatManager(context, TimeProvider.System);
        var actor = new ChatActor(Guid.CreateVersion7(), TenantId: null, []);

        await Assert.ThrowsAsync<AuthenticationFailedException>(() =>
            manager.StartConversationAsync(Guid.Empty, Guid.CreateVersion7()));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            manager.StartConversationAsync(Guid.CreateVersion7(), Guid.Empty));
        await Assert.ThrowsAsync<AuthenticationFailedException>(() =>
            manager.GetConversationsAsync(new ChatActor(Guid.Empty, TenantId: null, [])));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            manager.GetMessagesAsync(actor, Guid.Empty, beforeUtc: null, pageSize: 50));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            manager.GetMessagesAsync(actor, Guid.CreateVersion7(), beforeUtc: null, pageSize: 0));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            manager.SendMessageAsync(
                actor,
                Guid.CreateVersion7(),
                Guid.Empty,
                "Message"));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            manager.SendMessageAsync(
                actor,
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                " "));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            manager.SendMessageAsync(
                actor,
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                new string('x', ChatMessage.MaximumBodyLength + 1)));
    }

    [Fact]
    public async Task Discovery_request_guards_use_request_validation()
    {
        await using var context = CreateContext();
        var manager = new DiscoveryManager(context, TimeProvider.System);

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            manager.GetBusinessDetailAsync(Guid.Empty));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            manager.SearchBusinessesAsync(new BusinessSearchRequestDto
            {
                Latitude = 41
            }));
    }

    [Fact]
    public async Task Business_profile_uses_typed_request_and_access_failures()
    {
        await using var context = CreateContext();
        var manager = new BusinessProfileManager(context, TimeProvider.System);

        await Assert.ThrowsAsync<ForbiddenException>(() => manager.GetProfileAsync());
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            manager.ReplaceOpeningHoursAsync(new UpdateBusinessOpeningHoursDto()));
    }

    [Fact]
    public async Task Reminder_query_request_guard_uses_request_validation()
    {
        await using var context = CreateContext();
        var service = new AppointmentReminderQueryService(context);

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            service.GetForCustomerAsync(Guid.Empty));
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().Options;
        return new AppDbContext(options, new TestTenantService());
    }

    private sealed class TestTenantService : ITenantService
    {
        public Guid? GetTenantId() => null;
    }
}
