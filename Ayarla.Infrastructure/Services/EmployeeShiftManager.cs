using Ayarla.Application.DTOs.EmployeeShift;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Tenant;

namespace Ayarla.Infrastructure.Services;

public class EmployeeShiftManager : IEmployeeShiftManager
{
    private readonly IGenericRepository<EmployeeShiftLog> _shiftRepository;
    private readonly IGenericRepository<Employee> _employeeRepository;
    private readonly IUnitOfWork _unitOfWork;

    public EmployeeShiftManager(IGenericRepository<EmployeeShiftLog> shiftRepository,IGenericRepository<Employee> employeeRepository,IUnitOfWork unitOfWork)
    {
        _shiftRepository = shiftRepository;
        _employeeRepository = employeeRepository;
        _unitOfWork = unitOfWork;
    }
    public async Task<Guid> AddShiftAsync(CreateEmployeeShiftDto request)
    {
        var employee = await _employeeRepository.GetByIdAsync(request.EmployeeId);
        if(employee == null)
            throw new Exception("No employee found to add to the shift.");
        var newShift = new EmployeeShiftLog
        {
            EmployeeId = request.EmployeeId,
            ShiftDate = request.ShiftDate,
            StartTime = request.StartTime,
            EndTime = request.EndTime,
            Notes = request.Notes
        };
        await _shiftRepository.AddAsync(newShift);
        await _unitOfWork.SaveChangesAsync();

        return newShift.Id;
    }
    public async Task<List<EmployeeShiftDto>> GetShiftsByEmployeeIdAsync(Guid employeeId)
    {
        var shifts = await _shiftRepository.FindAsync(s => s.EmployeeId == employeeId);
        var shiftList = shifts.ToList();
        var dtoList = new List<EmployeeShiftDto>();
        foreach (var s in shiftList)
        {
            dtoList.Add(new EmployeeShiftDto
            {
                Id = s.Id,
                EmployeeId = s.EmployeeId,
                ShiftDate = s.ShiftDate,
                StartTime = s.StartTime,
                EndTime = s.EndTime,
                Notes = s.Notes
            });
        }
        return dtoList;
    }
    public async Task UpdateShiftAsync(Guid id, CreateEmployeeShiftDto request)
    {
        var shift = await _shiftRepository.GetByIdAsync(id);
        if(shift == null)
            throw new Exception("No shifts found to update.");
        
        shift.ShiftDate = request.ShiftDate;
        shift.StartTime = request.StartTime;
        shift.EndTime = request.EndTime;
        shift.Notes = request.Notes;

        _shiftRepository.Update(shift);
        await _unitOfWork.SaveChangesAsync();
    }
    public async Task DeleteShiftAsync(Guid id)
    {
        var shift = await _shiftRepository.GetByIdAsync(id);
        if(shift == null)
            throw new Exception("No shifts found to delete.");
        shift.IsActive = false;
        _shiftRepository.Update(shift);
        await _unitOfWork.SaveChangesAsync();
    }
}