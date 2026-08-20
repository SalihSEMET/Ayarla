using Ayarla.Application.DTOs.Dashboard;
using Ayarla.Application.DTOs.Employee;
using Ayarla.Application.DTOs.EmployeeService;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[Authorize(Policy = AuthorizationPolicies.Employee)]
[ApiController]
[Route("api/employee-portal")]
public sealed class EmployeePortalController : ControllerBase
{
    private readonly IEmployeePortalService _portalService;

    public EmployeePortalController(IEmployeePortalService portalService)
    {
        _portalService = portalService;
    }

    [HttpGet("me")]
    public async Task<ActionResult<EmployeeDto>> GetProfile() =>
        Ok(await _portalService.GetProfileAsync(User.GetRequiredUserId()));

    [HttpGet("appointments")]
    public async Task<ActionResult<IReadOnlyList<TenantAppointmentDto>>> GetAppointments(
        [FromQuery] DateOnly? date) =>
        Ok(await _portalService.GetAppointmentsAsync(User.GetRequiredUserId(), date));

    [HttpGet("services")]
    public async Task<ActionResult<IReadOnlyList<EmployeeServiceDto>>> GetServices() =>
        Ok(await _portalService.GetServicesAsync(User.GetRequiredUserId()));
}
