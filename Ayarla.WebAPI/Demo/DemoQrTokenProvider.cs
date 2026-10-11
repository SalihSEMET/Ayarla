using System.Security.Cryptography;
using System.Text;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Models.Attendance;
using Ayarla.Infrastructure.Attendance;

namespace Ayarla.WebAPI.Demo;

public sealed class DemoQrTokenProvider(IDemoWorkspace workspace, AttendanceQrOptions options, TimeProvider time)
    : IAttendanceQrTokenProvider
{
    private HmacAttendanceQrTokenProvider Provider()
    {
        var id = workspace.Id ?? throw new InvalidOperationException("Demo workspace required.");
        // Different visitors cannot scan each other's identical fixture business IDs.
        var key = HMACSHA256.HashData(Encoding.UTF8.GetBytes(options.SigningKey), id.ToByteArray());
        return new(new AttendanceQrOptions { SigningKey = Convert.ToBase64String(key),
            RefreshIntervalSeconds = options.RefreshIntervalSeconds, TokenLifetimeSeconds = options.TokenLifetimeSeconds,
            AllowedClockSkewSeconds = options.AllowedClockSkewSeconds }, time);
    }
    public int RefreshIntervalSeconds => options.RefreshIntervalSeconds;
    public AttendanceQrTokenResult Issue(Guid businessId) => Provider().Issue(businessId);
    public AttendanceQrTokenResult Validate(string token) => Provider().Validate(token);
}
