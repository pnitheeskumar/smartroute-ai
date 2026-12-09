using Microsoft.AspNetCore.Mvc;
using SmartRouteAI.Api.Models;
using SmartRouteAI.Api.Services;

namespace SmartRouteAI.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private const string RefreshCookieName = "sr_refresh_token";
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        var (response, refreshToken, error) = await _authService.RegisterAsync(request);
        if (error is not null || response is null || refreshToken is null)
        {
            return BadRequest(new { message = error ?? "Registration failed." });
        }

        SetRefreshCookie(refreshToken);
        return Ok(response);
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var (response, refreshToken, error) = await _authService.LoginAsync(request);
        if (error is not null || response is null || refreshToken is null)
        {
            return Unauthorized(new { message = error ?? "Invalid credentials." });
        }

        SetRefreshCookie(refreshToken);
        return Ok(response);
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest? request = null)
    {
        if (!Request.Cookies.TryGetValue(RefreshCookieName, out var refreshToken) || string.IsNullOrWhiteSpace(refreshToken))
        {
            refreshToken = request?.RefreshToken;
        }

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return Unauthorized(new { message = "No refresh cookie or token present." });
        }

        var (response, newRefreshToken, error) = await _authService.RefreshAsync(refreshToken);
        if (error is not null || response is null || newRefreshToken is null)
        {
            Response.Cookies.Delete(RefreshCookieName);
            return Unauthorized(new { message = error ?? "Invalid refresh token." });
        }

        SetRefreshCookie(newRefreshToken);
        return Ok(response);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenRequest? request = null)
    {
        if (!Request.Cookies.TryGetValue(RefreshCookieName, out var refreshToken) || string.IsNullOrWhiteSpace(refreshToken))
        {
            refreshToken = request?.RefreshToken;
        }
        await _authService.LogoutAsync(refreshToken);
        Response.Cookies.Delete(RefreshCookieName);
        return Ok(new { message = "Logged out." });
    }

    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request)
    {
        var token = await _authService.CreatePasswordResetTokenAsync(request.Email);
        // Never leak user existence in production; return demoToken only in Development if helpful,
        // or return generic confirmation message.
        return Ok(new
        {
            message = "If an account with that email exists, password reset instructions have been issued.",
            demoResetToken = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Development" ? token : null
        });
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request)
    {
        var ok = await _authService.ResetPasswordAsync(request);
        if (!ok)
        {
            return BadRequest(new { message = "Invalid or expired password reset token." });
        }

        return Ok(new { message = "Password updated successfully." });
    }

    private void SetRefreshCookie(string token)
    {
        Response.Cookies.Append(RefreshCookieName, token, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = Request.IsHttps,
            Expires = DateTimeOffset.UtcNow.AddDays(7),
            Path = "/"
        });
    }
}
