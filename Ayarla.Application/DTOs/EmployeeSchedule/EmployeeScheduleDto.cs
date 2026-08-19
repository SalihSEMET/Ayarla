namespace Ayarla.Application.DTOs.EmployeeSchedule;

public class EmployeeScheduleDto
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public DateOnly WorkDate { get; set; }
    public TimeOnly StartsAt { get; set; }
    public TimeOnly EndsAt { get; set; }
    public string? Notes { get; set; }
}
