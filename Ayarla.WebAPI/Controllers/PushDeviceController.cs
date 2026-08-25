using Ayarla.Application.DTOs.Notifications;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.WebAPI.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[ApiController]
[Authorize]
[Route("api/push-devices")]
public sealed class PushDeviceController : ControllerBase
{
    private readonly IPushDeviceService _pushDeviceService;

    public PushDeviceController(IPushDeviceService pushDeviceService)
    {
        _pushDeviceService = pushDeviceService;
    }

    [HttpPost]
    public async Task<IActionResult> Register(
        [FromBody] RegisterPushDeviceDto request,
        CancellationToken cancellationToken)
    {
        try
        {
            await _pushDeviceService.RegisterAsync(
                User.GetRequiredUserId(),
                request,
                cancellationToken);
            return NoContent();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpDelete("{deviceInstallationId}")]
    public async Task<IActionResult> Unregister(
        string deviceInstallationId,
        CancellationToken cancellationToken)
    {
        await _pushDeviceService.UnregisterAsync(
            User.GetRequiredUserId(),
            deviceInstallationId,
            cancellationToken);
        return NoContent();
    }
}
