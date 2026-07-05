using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using WhatsAppAI.Application.DTOs;
using WhatsAppAI.Infrastructure.Auth;

namespace WhatsAppAI.Infrastructure.Services;

public class AdminAuthService
{
    private readonly AdminOptions _adminOptions;
    private readonly JwtOptions _jwtOptions;

    public AdminAuthService(IOptions<AdminOptions> adminOptions, IOptions<JwtOptions> jwtOptions)
    {
        _adminOptions = adminOptions.Value;
        _jwtOptions = jwtOptions.Value;
    }

    public LoginResponseDto? Authenticate(LoginRequestDto request)
    {
        if (!string.Equals(request.Email, _adminOptions.Email, StringComparison.OrdinalIgnoreCase) ||
            request.Password != _adminOptions.Password)
        {
            return null;
        }

        var expiresAt = DateTime.UtcNow.AddMinutes(_jwtOptions.ExpirationMinutes);
        var token = GenerateToken(request.Email, expiresAt);

        return new LoginResponseDto
        {
            Token = token,
            ExpiresAt = expiresAt,
            Email = request.Email
        };
    }

    private string GenerateToken(string email, DateTime expiresAt)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtOptions.Secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(ClaimTypes.Email, email),
            new Claim(ClaimTypes.Role, "Admin")
        };

        var token = new JwtSecurityToken(
            issuer: _jwtOptions.Issuer,
            audience: _jwtOptions.Audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
