namespace Ayarla.WebAPI.Authorization;

public static class AuthorizationPolicies
{
    public const string PlatformAdmin = "platform-admin";
    public const string BusinessOwner = "business-owner";
    public const string Employee = "employee";
    public const string Customer = "customer";
    public const string QueueStaff = "queue-staff";
    public const string AppointmentStaff = "appointment-staff";
}
