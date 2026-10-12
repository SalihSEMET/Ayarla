using Ayarla.Infrastructure.Demo;
using Ayarla.WebAPI.Authorization;
using Ayarla.WebAPI.Demo;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Ayarla.WebAPI.Services;

namespace Ayarla.WebAPI.Controllers;

[ApiController, Route("api/demo"), AllowAnonymous]
public sealed class DemoController(DemoOptions options, DemoWorkspaceCatalog catalog) : ControllerBase
{
    [HttpGet("status")]
    public IActionResult Status() => Ok(new { enabled = options.Enabled });

    [HttpGet("mailbox"), EnableRateLimiting(RateLimitPolicies.Discovery)]
    public async Task<IActionResult> Mailbox([FromServices] AppDbContext db,
        [FromServices] ISecuritySecretProtector protector, CancellationToken ct)
    {
        if (!options.Enabled) return NotFound();
        var now = DateTime.UtcNow;
        var rows = await db.AccountEmailOutbox.AsNoTracking().Where(x => x.ExpiresAtUtc > now && x.ProtectedPayload != "")
            .OrderByDescending(x => x.CreatedAt).Take(20).ToListAsync(ct);
        return Ok(rows.Select(x =>
        {
            var message = JsonSerializer.Deserialize<AccountEmailMessage>(protector.Unprotect("email-outbox", x.ProtectedPayload));
            // The mailbox needs plain text only, never arbitrary HTML.
            return new { x.Id, x.CreatedAt, message = message is null ? null :
                new { message.Recipient, message.Subject, message.Body } };
        }));
    }

    [HttpPost("visits"), EnableRateLimiting(RateLimitPolicies.Identity)]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        if (!options.Enabled) return NotFound();
        try
        {
            var result = await catalog.CreateAsync(ct);
            return Ok(new { capability = result.Capability, expiresAtUtc = result.Lease.ExpiresAtUtc });
        }
        catch (Microsoft.Data.SqlClient.SqlException e) when (e.Number == 51001)
        {
            Response.Headers.RetryAfter = "60";
            return StatusCode(503, new { code = "demo-capacity", detail = "Demo şu an dolu. Biraz sonra tekrar dene." });
        }
        catch (Microsoft.Data.SqlClient.SqlException e) when (e.Number == 51005)
        {
            Response.Headers.RetryAfter = "15";
            return StatusCode(503, new { code = "demo-pool-preparing", detail = "Hazır demo alanları arka planda yenileniyor. Kısa süre sonra tekrar dene." });
        }
    }

    [HttpDelete("visits/current")]
    public async Task<IActionResult> End(CancellationToken ct)
    {
        if (!options.Enabled) return NotFound();
        await catalog.EndAsync(Request.Headers[DemoSchema.Header].SingleOrDefault(), ct);
        return NoContent();
    }

    [HttpPost("visits/current/heartbeat"), EnableRateLimiting(RateLimitPolicies.Discovery)]
    public async Task<IActionResult> Heartbeat(CancellationToken ct)
    {
        if (!options.Enabled) return NotFound();
        var lease = await catalog.RenewAsync(Request.Headers[DemoSchema.Header].SingleOrDefault(), ct);
        if (lease is null) return Conflict(new { errorCode = "demo-visit-required", detail = "Demo ziyaretin sona erdi. Yeni ziyaret başlat." });
        return Ok(new { expiresAtUtc = lease.ExpiresAtUtc });
    }
}
