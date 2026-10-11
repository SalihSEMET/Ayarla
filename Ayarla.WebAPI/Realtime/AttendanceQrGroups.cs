namespace Ayarla.WebAPI.Realtime;

public static class AttendanceQrGroups
{
    public static string ForTenant(Guid tenantId, Guid? workspaceId = null) => $"attendance-qr:{workspaceId?.ToString("N") ?? "standard"}:{tenantId:N}";
}
