using System.Globalization;
using System.Text;
using Ayarla.Domain.Enums;

namespace Ayarla.Infrastructure.Services;

public static class AppointmentCalendarFormatter
{
    // RFC 5545: UTC instants, escaped TEXT, CRLF and at most 75 UTF-8 octets per content line.
    public static string Format(Guid id, DateTime start, DateTime end, DateTime stamp, string summary, AppointmentStatus status, int sequence)
    {
        if (id == Guid.Empty || start.Kind != DateTimeKind.Utc || end.Kind != DateTimeKind.Utc || stamp.Kind != DateTimeKind.Utc || end <= start || sequence < 0)
            throw new ArgumentException("Calendar export requires an identity, UTC window and non-negative revision.");
        static string Utc(DateTime value) => value.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        static string Text(string value) => value.Replace("\\", "\\\\").Replace("\r\n", "\n").Replace("\r", "\n")
            .Replace("\n", "\\n").Replace(";", "\\;").Replace(",", "\\,");
        var lines = new[] { "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//Ayarla//Education Calendar//TR", "CALSCALE:GREGORIAN", "BEGIN:VEVENT",
            $"UID:{id:N}@ayarla.local", $"DTSTAMP:{Utc(stamp)}", $"LAST-MODIFIED:{Utc(stamp)}", $"SEQUENCE:{sequence}",
            $"DTSTART:{Utc(start)}", $"DTEND:{Utc(end)}", "SUMMARY:" + Text(summary),
            "STATUS:" + (status == AppointmentStatus.Canceled ? "CANCELLED" : status == AppointmentStatus.Pending ? "TENTATIVE" : "CONFIRMED"),
            "END:VEVENT", "END:VCALENDAR" };
        var output = new StringBuilder();
        foreach (var line in lines)
        {
            var octets = 0;
            foreach (var rune in line.EnumerateRunes())
            {
                if (octets + rune.Utf8SequenceLength > 75) { output.Append("\r\n "); octets = 1; }
                output.Append(rune.ToString()); octets += rune.Utf8SequenceLength;
            }
            output.Append("\r\n");
        }
        return output.ToString();
    }
}
