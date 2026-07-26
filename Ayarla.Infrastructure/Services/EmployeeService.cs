using Ayarla.Application.DTOs.Employee;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Tenant;

namespace Ayarla.Infrastructure.Services;

public class EmployeeService : IEmployeeService
{
    private readonly IGenericRepository<Employee> _employeeRepository;
    private readonly IUnitOfWork _unitOfWork;

    public EmployeeService(IGenericRepository<Employee> employeeRepository, IUnitOfWork unitOfWork)
    {
        _employeeRepository = employeeRepository;
        _unitOfWork = unitOfWork;
    }
    
    public async Task<Guid> CreateEmployeeAsync(CreateEmployeeDto request)
    {
        var employee = new Employee
        {
            FirstName = request.FirstName,
            LastName = request.LastName,
            Title = request.Title,
            Email = request.Email
        };
        await _employeeRepository.AddAsync(employee);
        await _unitOfWork.SaveChangesAsync();
        return employee.Id;
    }
    public async Task<List<EmployeeDto>> GetAllEmployeesAsync()
    {
        var employees = await _employeeRepository.GetAllAsync();
        return employees.Select(e => new EmployeeDto
        {
            Id = e.Id,
            FirstName = e.FirstName,
            LastName = e.LastName,
            Title = e.Title,
            Email = e.Email,
            IsActive = e.IsActive,
            CreatedAt = e.CreatedAt
        }).ToList();
    }
    public async Task<EmployeeDto> GetEmployeeByIdAsync(Guid id)
    {
        var employee = await _employeeRepository.GetByIdAsync(id);
        if(employee == null)
        {
            throw new Exception("No employee found.");
        }
        return new EmployeeDto
        {
            Id = employee.Id,
            FirstName = employee.FirstName,
            LastName = employee.LastName,
            Title = employee.Title,
            Email = employee.Email,
            IsActive = employee.IsActive,
            CreatedAt = employee.CreatedAt
        };
    }
    public async Task UpdateEmployeeAsync(Guid id, CreateEmployeeDto request)
    {
        var employee = await _employeeRepository.GetByIdAsync(id);
        if(employee == null)
        {
            throw new Exception("No employees found to update.");
        }
        employee.FirstName = request.FirstName;
        employee.LastName = request.LastName;
        employee.Title = request.Title;
        employee.Email = request.Email;
        _employeeRepository.Update(employee);
        await _unitOfWork.SaveChangesAsync();
    }
    public async Task DeleteEmployeeAsync(Guid id)
    {
        var employee = await _employeeRepository.GetByIdAsync(id);
        if(employee == null)
        {
            throw new Exception("No employees found to delete");
        }
        employee.IsActive = false;

        _employeeRepository.Update(employee);
        await _unitOfWork.SaveChangesAsync();
        
    }
}