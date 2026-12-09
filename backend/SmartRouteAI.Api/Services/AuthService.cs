using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SmartRouteAI.Api.Data;
using SmartRouteAI.Api.Models;

namespace SmartRouteAI.Api.Services;

public interface IAuthService
{
    Task<(AuthResponse? Response, string? RefreshToken, string? Error)> RegisterAsync(RegisterRequest request);
    Task<(AuthResponse? Response, string? RefreshToken, string? Error)> LoginAsync(LoginRequest request);
    Task<(AuthResponse? Response, string? RefreshToken, string? Error)> RefreshAsync(string refreshToken);
    Task LogoutAsync(string? refreshToken);
    Task<string?> CreatePasswordResetTokenAsync(string email);
    Task<bool> ResetPasswordAsync(ResetPasswordRequest request);
}

public class AuthService : IAuthService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly IEmailService _emailService;

    public AuthService(AppDbContext db, IConfiguration config, IEmailService emailService)
    {
        _db = db;
        _config = config;
        _emailService = emailService;
    }

    public async Task<(AuthResponse? Response, string? RefreshToken, string? Error)> RegisterAsync(RegisterRequest request)
    {
        var fullName = request.FullName?.Trim() ?? string.Empty;
        if (fullName.Length < 2)
        {
            return (null, null, "Full name must be at least 2 characters.");
        }

        if (!InputValidation.IsValidPassword(request.Password, out var pwdError))
        {
            return (null, null, pwdError);
        }

        var rawRole = string.IsNullOrWhiteSpace(request.Role) ? "Customer" : request.Role.Trim();
        if (!InputValidation.PublicRegisterRoles.Contains(rawRole))
        {
            return (null, null, "Role must be either Customer or Driver.");
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email.ToLower() == normalizedEmail))
        {
            return (null, null, "An account with this email already exists.");
        }

        var role = rawRole;

        var user = new User
        {
            FullName = fullName,
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password, workFactor: 10),
            Role = role,
            CreatedAt = DateTime.UtcNow
        };

        var refreshToken = GenerateSecureToken();
        user.RefreshToken = refreshToken;
        user.RefreshTokenExpiry = DateTime.UtcNow.AddDays(_config.GetValue("Jwt:RefreshTokenDays", 7));

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        if (role == "Driver")
        {
            _db.Operators.Add(new Operator
            {
                UserId = user.Id,
                FullName = user.FullName,
                RoleTitle = "Driver",
                LicenseNumber = $"CDL-NEW-{user.Id:D4}",
                ExperienceYears = 2,
                Rating = 4.7,
                AvatarSeed = Uri.EscapeDataString(user.FullName),
                Status = "OnDuty"
            });
            await _db.SaveChangesAsync();
        }

        var (token, expires) = GenerateJwt(user);
        return (new AuthResponse(token, expires, new AuthUserDto(user.Id, user.FullName, user.Email, user.Role), refreshToken), refreshToken, null);
    }

    public async Task<(AuthResponse? Response, string? RefreshToken, string? Error)> LoginAsync(LoginRequest request)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail);
        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return (null, null, "Invalid email or password.");
        }

        var refreshToken = GenerateSecureToken();
        user.RefreshToken = refreshToken;
        user.RefreshTokenExpiry = DateTime.UtcNow.AddDays(_config.GetValue("Jwt:RefreshTokenDays", 7));
        await _db.SaveChangesAsync();

        var (token, expires) = GenerateJwt(user);
        return (new AuthResponse(token, expires, new AuthUserDto(user.Id, user.FullName, user.Email, user.Role), refreshToken), refreshToken, null);
    }

    public async Task<(AuthResponse? Response, string? RefreshToken, string? Error)> RefreshAsync(string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return (null, null, "Missing refresh token.");
        }

        var user = await _db.Users.FirstOrDefaultAsync(u =>
            u.RefreshToken == refreshToken &&
            u.RefreshTokenExpiry != null &&
            u.RefreshTokenExpiry > DateTime.UtcNow);

        if (user is null)
        {
            return (null, null, "Invalid or expired refresh token.");
        }

        var newRefreshToken = GenerateSecureToken();
        user.RefreshToken = newRefreshToken;
        user.RefreshTokenExpiry = DateTime.UtcNow.AddDays(_config.GetValue("Jwt:RefreshTokenDays", 7));
        await _db.SaveChangesAsync();

        var (token, expires) = GenerateJwt(user);
        return (new AuthResponse(token, expires, new AuthUserDto(user.Id, user.FullName, user.Email, user.Role), newRefreshToken), newRefreshToken, null);
    }

    public async Task LogoutAsync(string? refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return;

        var user = await _db.Users.FirstOrDefaultAsync(u => u.RefreshToken == refreshToken);
        if (user is not null)
        {
            user.RefreshToken = null;
            user.RefreshTokenExpiry = null;
            await _db.SaveChangesAsync();
        }
    }

    public async Task<string?> CreatePasswordResetTokenAsync(string email)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail);
        if (user is null) return null;

        var resetToken = GenerateSecureToken()[..24];
        user.ResetToken = resetToken;
        user.ResetTokenExpiry = DateTime.UtcNow.AddMinutes(15);
        await _db.SaveChangesAsync();

        var frontendUrl = (Environment.GetEnvironmentVariable("FRONTEND_URL") ?? _config["FrontendUrl"] ?? "http://localhost:5173")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0]
            .TrimEnd('/');
        var resetLink = $"{frontendUrl}/forgot-password?token={Uri.EscapeDataString(resetToken)}";
        await _emailService.SendNotificationEmailAsync(
            user.Id,
            user.Email,
            null,
            "PasswordReset",
            "SmartRoute AI Password Reset Request",
            $"Use token <strong>{resetToken}</strong> or visit <a href=\"{resetLink}\">Reset Password</a> (valid for 15 minutes).");

        return resetToken;
    }

    public async Task<bool> ResetPasswordAsync(ResetPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Token) || !InputValidation.IsValidPassword(request.NewPassword, out _))
        {
            return false;
        }

        var cleanToken = request.Token.Trim();
        var user = await _db.Users.FirstOrDefaultAsync(u =>
            u.ResetToken == cleanToken &&
            u.ResetTokenExpiry != null &&
            u.ResetTokenExpiry > DateTime.UtcNow);

        if (user is null) return false;

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword, workFactor: 10);
        user.ResetToken = null;
        user.ResetTokenExpiry = null;
        user.RefreshToken = null;
        user.RefreshTokenExpiry = null;
        await _db.SaveChangesAsync();
        return true;
    }

    private (string Token, DateTime ExpiresAtUtc) GenerateJwt(User user)
    {
        var secret = Environment.GetEnvironmentVariable("JWT_SECRET")
            ?? _config["Jwt:Secret"]
            ?? "SmartRouteAI_SuperSecret_Signing_Key_2026_ChangeInProd!";
        var issuer = _config["Jwt:Issuer"] ?? "SmartRouteAI";
        var audience = _config["Jwt:Audience"] ?? "SmartRouteAI.Client";
        var minutes = _config.GetValue("Jwt:AccessTokenMinutes", 30);

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expires = DateTime.UtcNow.AddMinutes(minutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Role, user.Role)
        };

        var jwt = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expires,
            signingCredentials: creds);

        return (new JwtSecurityTokenHandler().WriteToken(jwt), expires);
    }

    private static string GenerateSecureToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(48);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }
}
