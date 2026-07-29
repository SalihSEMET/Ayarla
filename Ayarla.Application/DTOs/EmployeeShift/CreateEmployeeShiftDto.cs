namespace Ayarla.Application.DTOs.EmployeeShift;

public class CreateEmployeeShiftDto
{
    public Guid EmployeeId { get; set; }
    public DateTime ShiftDate { get; set; }
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public string? Notes { get; set; }
}