using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.EmployeeService;

public class CreateEmployeeServiceDto
{
    public Guid EmployeeId { get; set; }

    [Required]
    [StringLength(200, MinimumLength = 2)]
    public string ServiceName { get; set; } = string.Empty;

    [Range(5, 1440)]
    public int DurationInMinutes { get; set; }

    [Range(0, 240)]
    public int BufferInMinutes { get; set; }

    [Range(typeof(decimal), "0", "999999999.99",
        ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public decimal Price { get; set; }
}
