using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.SignalR;

namespace Ayarla.WebAPI.Realtime;

public sealed class SubjectUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection)
    {
        var user = connection.User?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        var workspace = connection.User?.FindFirst(Ayarla.Infrastructure.Demo.DemoSchema.Claim)?.Value;
        return user is null ? null : workspace is null ? user : $"{workspace}:{user}";
    }
}
