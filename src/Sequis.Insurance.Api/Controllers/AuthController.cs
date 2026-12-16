using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Sequis.Insurance.Application.DTOs;
using Sequis.Insurance.Application.Services;

namespace Sequis.Insurance.Api.Controllers;

/// <summary>
/// Authentication endpoints: registration, login, token refresh and logout.
/// </summary>
[ApiController]
[Route("api/auth")]
[Produces("application/json")]
[AllowAnonymous]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService) => _authService = authService;

    /// <summary>Creates a new user account. No tokens are returned; log in afterwards.</summary>
    /// <remarks>
    /// Username: 3-50 characters, letters, digits, dot, underscore or hyphen (unique, case-insensitive).
    /// Password: 8-128 characters with at least one letter and one digit.
    /// </remarks>
    /// <response code="201">The user was created.</response>
    /// <response code="400">Validation failed (missing fields, weak password, invalid username).</response>
    /// <response code="409">The username is already taken.</response>
    /// <response code="429">Too many registration requests from this client.</response>
    [HttpPost("register")]
    [EnableRateLimiting("auth-register")]
    [ProducesResponseType(typeof(RegisterResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken cancellationToken)
    {
        var response = await _authService.RegisterAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, response);
    }

    /// <summary>Authenticates a user and returns an access token and a refresh token.</summary>
    /// <response code="200">Tokens issued.</response>
    /// <response code="400">Missing credentials.</response>
    /// <response code="401">Invalid username or password.</response>
    /// <response code="429">Too many failed login attempts from this client.</response>
    [HttpPost("login")]
    [EnableRateLimiting("auth-login")]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<TokenResponse>> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var response = await _authService.LoginAsync(request, cancellationToken);
        return Ok(response);
    }

    /// <summary>
    /// Exchanges a valid refresh token for a new access token and a new (rotated) refresh token.
    /// Reusing an already rotated token revokes every refresh token of that user.
    /// </summary>
    /// <response code="200">New tokens issued.</response>
    /// <response code="400">The refresh token is missing.</response>
    /// <response code="401">The refresh token is unknown, expired, revoked or reused.</response>
    [HttpPost("refresh")]
    [EnableRateLimiting("auth-refresh")]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TokenResponse>> Refresh([FromBody] RefreshRequest request, CancellationToken cancellationToken)
    {
        var response = await _authService.RefreshAsync(request, cancellationToken);
        return Ok(response);
    }

    /// <summary>Revokes the supplied refresh token. The operation is idempotent.</summary>
    /// <response code="204">The token is revoked (or was already revoked).</response>
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest request, CancellationToken cancellationToken)
    {
        await _authService.LogoutAsync(request, cancellationToken);
        return NoContent();
    }
}
