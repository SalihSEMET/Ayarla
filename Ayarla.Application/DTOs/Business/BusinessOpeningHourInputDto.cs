namespace Ayarla.Application.DTOs.Business;

public sealed class BusinessOpeningHourInputDto
{
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly? OpensAt { get; set; }
    public TimeOnly? ClosesAt { get; set; }
    public bool IsClosed { get; set; }
    public bool IsOpen24Hours { get; set; }
}
