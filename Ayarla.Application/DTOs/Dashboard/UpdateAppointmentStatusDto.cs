namespace Ayarla.Application.DTOs.Dashboard;

public class UpdateAppointmentStatusDto
{
    public Guid TenantId { get; set; }
    public int NewStatus { get; set; } 
}