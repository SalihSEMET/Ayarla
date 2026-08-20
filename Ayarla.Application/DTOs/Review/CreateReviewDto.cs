namespace Ayarla.Application.DTOs.Review;

public class CreateReviewDto
{
    public Guid BusinessId { get; set; }
    public Guid AppointmentId { get; set; }
    public int Rating { get; set; }
    public string? Comment { get; set; } 
}
