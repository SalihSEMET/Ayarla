using Ayarla.Application.DTOs.Attendance;

namespace Ayarla.Application.Interfaces.Services;

public interface IAttendanceManager
{
    Task<AttendanceQrCodeDto> GetCurrentQrCodeAsync();
    Task<AttendanceScanResultDto> ScanAsync(Guid userId, string token);
    Task<IReadOnlyList<AttendanceShiftDto>> GetMyShiftsAsync(Guid userId, DateOnly? localDate);
    Task<IReadOnlyList<AttendanceShiftDto>> GetTenantShiftsAsync(DateOnly? localDate);
}
