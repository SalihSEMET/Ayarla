namespace Ayarla.Application.DTOs.Discovery;

public class PublicEmployeeDto
{
    public Guid Id { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Biography { get; set; } = "";
    public string? PhotoUrl { get; set; }
    public IReadOnlyList<PublicServiceDto> Services { get; set; } = [];
}
