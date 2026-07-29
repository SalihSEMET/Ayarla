using System.Data.Common;
using Ayarla.Application.DTOs.EmployeeService;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Tenant;

namespace Ayarla.Infrastructure.Services;

public class EmployeeServiceManager : IEmployeeServiceManager
{
    private readonly IGenericRepository<Ayarla.Domain.Entities.Tenant.EmployeeService> _serviceRepository;
    private readonly IGenericRepository<Employee> _employeeRepository;
    private readonly IUnitOfWork _unitOfWork;

    public EmployeeServiceManager(IGenericRepository<Ayarla.Domain.Entities.Tenant.EmployeeService> serviceRepository, IGenericRepository<Employee> employeeRepository, IUnitOfWork unitOfWork)
    {
        _serviceRepository = serviceRepository;
        _employeeRepository = employeeRepository;
        _unitOfWork = unitOfWork;
    }
    
    public async Task<Guid> AddServiceAsync(CreateEmployeeServiceDto request)
    {
        var employee = await _employeeRepository.GetByIdAsync(request.EmployeeId);
        if(employee == null)
        throw new Exception("No employees found to add the service.");

        var newService = new Ayarla.Domain.Entities.Tenant.EmployeeService
        {
            EmployeeId = request.EmployeeId,
            ServiceName = request.ServiceName,
            DurationInMinutes = request.DuractionInMinutes,
            Price = request.Price,
            IsApprovedByManager = true
        };
        await _serviceRepository.AddAsync(newService);
        await _unitOfWork.SaveChangesAsync();
        
        return newService.Id;
    }


    public async Task<List<EmployeeServiceDto>> GetServicesByEmployeeIdAsync(Guid employeeId)
    {
        var services = await _serviceRepository.FindAsync(s => s.EmployeeId == employeeId);
        var serviceList = services.ToList();
        var dtoList = new List<EmployeeServiceDto>();
        
        foreach (var s in serviceList)
        {
            dtoList.Add(new EmployeeServiceDto
            {
                Id = s.Id,
                EmployeeId = s.EmployeeId,
                ServiceName = s.ServiceName,
                DurationInMinutes = s.DurationInMinutes,
                Price = s.Price,
                IsApprovedByManager = s.IsApprovedByManager,
                IsActive = s.IsActive
            });
        }

        return dtoList;
    }

    public async Task UpdateServiceAsync(Guid id , CreateEmployeeServiceDto request)
    {
        var service = await _serviceRepository.GetByIdAsync(id);
        if(service == null)
            throw new Exception("No services found to update.");
        service.ServiceName = request.ServiceName;
        service.DurationInMinutes = request.DuractionInMinutes;
        service.Price = request.Price;

        _serviceRepository.Update(service);
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeleteServiceAsync(Guid id)
    {
        var service = await _serviceRepository.GetByIdAsync(id);
        if(service == null)
            throw new Exception("No service found to delete.");
        service.IsActive = false;

        _serviceRepository.Update(service);
        await _unitOfWork.SaveChangesAsync();
    }

}