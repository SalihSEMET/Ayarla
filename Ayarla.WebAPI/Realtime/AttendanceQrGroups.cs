namespace Ayarla.WebAPI.Realtime;

public static class AttendanceQrGroups
{
    public static string ForTenant(Guid tenantId) => $"attendance-qr:{tenantId:N}";
}
