using System.Text;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Services;

namespace Ayarla.Infrastructure.Tests.Services;

public sealed class AppointmentCalendarFormatterTests
{
    [Fact]
    public void ExportsUtcAndEscapesPropertyInjectionWithoutSplittingUtf8()
    {
        var now = new DateTime(2030, 1, 1, 9, 0, 0, DateTimeKind.Utc);
        var text = AppointmentCalendarFormatter.Format(Guid.NewGuid(), now, now.AddMinutes(30), now,
            new string('İ', 80) + "\r\nATTENDEE:fake;value,other", AppointmentStatus.Approved, 2);
        Assert.Contains("DTSTART:20300101T090000Z\r\n", text);
        Assert.Contains("SEQUENCE:2\r\n", text);
        Assert.DoesNotContain("\r\nATTENDEE:", text);
        Assert.Contains("\\nATTENDEE:fake\\;value\\,other", text.Replace("\r\n ", ""));
        Assert.All(text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries), line => Assert.True(Encoding.UTF8.GetByteCount(line) <= 75));
    }
}
