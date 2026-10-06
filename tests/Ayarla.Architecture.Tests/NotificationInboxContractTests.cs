using Ayarla.Application.DTOs.Notifications;
using Ayarla.WebAPI.Controllers;
using Ayarla.WebAPI.Hubs;
using Ayarla.WebAPI.Realtime;
using Microsoft.AspNetCore.Authorization;

namespace Ayarla.Architecture.Tests;

public sealed class NotificationInboxContractTests
{
    [Theory]
    [InlineData(typeof(NotificationInboxController))]
    [InlineData(typeof(NotificationInboxHub))]
    public void Inbox_surfaces_require_authentication_without_customer_only_policy(Type type)
    {
        var attributes = type.GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>().ToArray();
        Assert.NotEmpty(attributes);
        Assert.All(attributes, attribute => Assert.Null(attribute.Policy));
        Assert.Empty(type.GetCustomAttributes(typeof(AllowAnonymousAttribute), true));
        Assert.Null(typeof(NotificationPreferenceDto).GetProperty("UserId"));
    }

    [Fact]
    public void Presence_counts_connections_not_just_users()
    {
        var presence = new NotificationPresence();
        var user = Guid.NewGuid();
        presence.Connect(user, "one");
        presence.Connect(user, "two");
        presence.Disconnect(user, "one");
        Assert.True(presence.IsOnline(user));
        presence.Disconnect(user, "two");
        Assert.False(presence.IsOnline(user));
    }
}
