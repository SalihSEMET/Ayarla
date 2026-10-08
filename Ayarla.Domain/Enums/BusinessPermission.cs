namespace Ayarla.Domain.Enums;

[Flags]
public enum BusinessPermission
{
    None = 0,
    ViewCalendar = 1,
    ManageCalendar = 2,
    ManageSchedules = 4,
    ViewFinance = 8,
    All = ViewCalendar | ManageCalendar | ManageSchedules | ViewFinance
}
