using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Tenant;

public class Review : BaseEntity
{
    public Guid AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }
    
    public Guid CustomerId { get; set; }
    
    public Guid EmployeeId { get; set; } 
    
    public int Rating { get; set; } 
    public string? Comment { get; set; }
}