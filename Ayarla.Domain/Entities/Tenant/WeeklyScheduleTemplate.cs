using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Tenant;

public sealed class WeeklyScheduleTemplate : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid EmployeeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public List<WeeklyScheduleDay> Days { get; set; } = [];
}

public sealed class WeeklyScheduleDay : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid TemplateId { get; set; }
    public int DayOfWeek { get; set; }
    public TimeOnly StartsAt { get; set; }
    public TimeOnly EndsAt { get; set; }
}
