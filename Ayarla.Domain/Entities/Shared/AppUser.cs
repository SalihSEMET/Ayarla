using Ayarla.Domain.Common;
using Ayarla.Domain.Entities.Tenant;

namespace Ayarla.Domain.Entities.Shared;

public class AppUser : BaseEntity
{
    public bool IsTrustSuspended { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string NormalizedEmail { get; set; } = string.Empty;
    public DateTime? EmailVerifiedAtUtc { get; set; }
    public long SecurityRevision { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTime? LockedUntilUtc { get; set; }
    public string? ProtectedMfaSecret { get; set; }
    public string? ProtectedPendingMfaSecret { get; set; }
    public DateTime? PendingMfaExpiresAtUtc { get; set; }
    public long LastMfaTimeWindow { get; set; } = -1;
    public byte[] SecurityRowVersion { get; set; } = [];
    public long AppointmentBookingRevision { get; private set; }
    public ICollection<UserRoleAssignment> RoleAssignments { get; set; } = new List<UserRoleAssignment>();
    public ICollection<AuthSession> Sessions { get; set; } = new List<AuthSession>();
    public ICollection<Business> OwnedBusinesses { get; set; } = new List<Business>();
    public ICollection<Appointment> CustomerAppointments { get; set; } = new List<Appointment>();
    public ICollection<Review> CustomerReviews { get; set; } = new List<Review>();
    public ICollection<Employee> EmployeeProfiles { get; set; } = new List<Employee>();
    public ICollection<Conversation> CustomerConversations { get; set; } = new List<Conversation>();
    public ICollection<ChatMessage> SentChatMessages { get; set; } = new List<ChatMessage>();
    public ICollection<AppointmentReminder> AppointmentReminders { get; set; } = new List<AppointmentReminder>();
    public ICollection<QueueEntry> QueueEntries { get; set; } = new List<QueueEntry>();
    public ICollection<DevicePushToken> DevicePushTokens { get; set; } = new List<DevicePushToken>();
}
