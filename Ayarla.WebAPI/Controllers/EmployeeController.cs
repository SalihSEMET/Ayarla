using Ayarla.Application.DTOs.Employee;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
[ApiController]
[Route("api/[controller]")]
public class EmployeeController : ControllerBase
{
    private readonly IEmployeeService _employeeService;
    public EmployeeController(IEmployeeService employeeService)
    {
        _employeeService = employeeService;
    }
    [HttpPost]
    public async Task<IActionResult> CreateEmployee([FromBody] CreateEmployeeDto request)
    {
        try
        {
            var id = await _employeeService.CreateEmployeeAsync(request);
            return Ok(new {message = "Employee Successfully Added" , employeeId = id});
        }
        catch(Exception ex)
        {
            return BadRequest(new{message = ex.Message});
        }
    }
    [HttpGet]
    public async Task<IActionResult> GetAllEmployees()
    {
        try
        {
            var employees = await _employeeService.GetAllEmployeesAsync();
            return Ok(employees);
        }
        catch(Exception ex)
        {
            return BadRequest(new {message = ex.Message});
        }
    }
    [HttpGet("{id}")]
    public async Task<IActionResult> GetEmployeeById(Guid id)
    {
        try
        {
            var employee = await _employeeService.GetEmployeeByIdAsync(id);
            return Ok(employee);
        }
        catch(Exception ex)
        {
            return BadRequest(new {message = ex.Message});
        }
    }
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateEmployee(Guid id,[FromBody] CreateEmployeeDto request)
    {
        try
        {
            await _employeeService.UpdateEmployeeAsync(id,request);
            return Ok(new {message = "Employee Successfully Updated"});
        }
        catch(Exception ex)
        {
            return BadRequest(new {message = ex.Message});
        }
    }
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteEmployee(Guid id)
    {
        try
        {
            await _employeeService.DeleteEmployeeAsync(id);
            return Ok(new {message = "Employee Successfully Deleted"});
        }
        catch(Exception ex)
        {
            return BadRequest(new {message = ex.Message});
        }
    }
}
