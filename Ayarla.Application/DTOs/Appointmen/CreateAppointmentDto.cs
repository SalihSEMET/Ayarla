namespace Ayarla.Application.DTOs.Appointment;

public class CreateAppointmentDto
{
    public Guid TenantId { get; set; }
    public Guid EmployeeId { get; set; }
    public Guid EmployeeServiceId { get; set; }
    public DateTime AppointmentDate { get; set; }
    public TimeSpan StartTime { get; set; }
    public string? CustomerNote { get; set; }
}