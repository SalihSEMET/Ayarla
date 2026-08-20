namespace Ayarla.Application.DTOs.Discovery;

public sealed class PublicBusinessOpeningHourDto
{
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly? OpensAt { get; set; }
    public TimeOnly? ClosesAt { get; set; }
    public bool IsClosed { get; set; }
    public bool IsOpen24Hours { get; set; }
}
