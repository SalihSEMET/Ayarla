using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.EmployeeService;

public class RejectEmployeeServiceDto
{
    [Required]
    [StringLength(500, MinimumLength = 2)]
    public string Reason { get; set; } = string.Empty;
}
