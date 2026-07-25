using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Ayarla.WebAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TestController : ControllerBase
{
    // 1. KORUMASIZ ALAN: Herkes girebilir
    [HttpGet("public")]
    public IActionResult GetPublic()
    {
        return Ok(new { message = "Bu uç noktaya herkes (Token'sız) erişebilir." });
    }

    // 2. KORUMALI ALAN: Sadece geçerli bir JWT Token'ı olanlar girebilir
    [Authorize]
    [HttpGet("secure")]
    public IActionResult GetSecure()
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        var role = User.FindFirstValue(ClaimTypes.Role);
        return Ok(new { message = $"Sisteme başarıyla girdin! E-Postan: {email}, Rolün: {role}" });
    }

    // 3. SIKI KORUMALI ALAN: Sadece Token'ı olan ve rolü "SuperAdmin" olanlar girebilir
    [Authorize(Roles = "SuperAdmin")]
    [HttpGet("admin-only")]
    public IActionResult GetAdminOnly()
    {
        return Ok(new { message = "Tebrikler! Sistemin sahibi (Süper Admin) olarak bu gizli veriye ulaştın." });
    }
}