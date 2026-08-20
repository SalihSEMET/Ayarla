using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Business;

public sealed class UpdateBusinessOpeningHoursDto
{
    [Required]
    [MinLength(7)]
    [MaxLength(7)]
    public List<BusinessOpeningHourInputDto> Days { get; set; } = [];
}
