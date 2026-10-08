namespace Ayarla.Domain.Enums;

public enum AppointmentStatusReason
{
    Created = 1,
    Approved = 2,
    RejectedByBusiness = 3,
    CanceledByCustomer = 4,
    CanceledByBusiness = 5,
    CheckedIn = 6,
    ServiceStarted = 7,
    ServiceCompleted = 8,
    ManualNoShow = 9,
    AutomaticNoShow = 10,
    ApprovalExpired = 11,
    LegacyImport = 12,
    Rescheduled = 13
}
