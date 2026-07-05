using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Infrastructure.Services;

namespace WhatsAppAI.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AdminAuthService _authService;

    public AuthController(AdminAuthService authService)
    {
        _authService = authService;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public ActionResult<LoginResponseDto> Login([FromBody] LoginRequestDto request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new { error = "Email and password are required." });
        }

        var result = _authService.Authenticate(request);
        if (result is null)
        {
            return Unauthorized(new { error = "Invalid email or password." });
        }

        return Ok(result);
    }
}
