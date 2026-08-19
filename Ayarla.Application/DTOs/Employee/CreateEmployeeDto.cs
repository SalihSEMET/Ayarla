using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Employee;

public class CreateEmployeeDto
{
    [Required]
    [EmailAddress]
    [StringLength(320)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(150, MinimumLength = 2)]
    public string Title { get; set; } = string.Empty;
}
