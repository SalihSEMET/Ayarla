using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.EmployeeService;

public class ProposeEmployeeServiceDto
{
    [Required]
    [StringLength(200, MinimumLength = 2)]
    public string ServiceName { get; set; } = string.Empty;

    [Range(5, 1440)]
    public int ProposedDurationInMinutes { get; set; }

    [Range(0, 240)]
    public int ProposedBufferInMinutes { get; set; }
}
