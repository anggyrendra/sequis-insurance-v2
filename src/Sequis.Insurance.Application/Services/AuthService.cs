using Microsoft.Extensions.Logging;
using Sequis.Insurance.Application.DTOs;
using Sequis.Insurance.Application.Interfaces;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.Application.Services;

public interface IAuthService
{
    Task<RegisterResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    Task<TokenResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    Task<TokenResponse> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken = default);

    Task LogoutAsync(LogoutRequest request, CancellationToken cancellationToken = default);
}

public class AuthService : IAuthService
{
    private readonly IUserRepository _users;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<AuthService> _logger;

    // Used to keep the response time of "unknown user" close to "wrong password" so the
    // endpoint cannot be used to enumerate valid usernames.
    private readonly Lazy<string> _dummyHash;

    public AuthService(
        IUserRepository users,
        IRefreshTokenRepository refreshTokens,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        ITokenService tokenService,
        IDateTimeProvider clock,
        ILogger<AuthService> logger)
    {
        _users = users;
        _refreshTokens = refreshTokens;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _clock = clock;
        _logger = logger;
        _dummyHash = new Lazy<string>(() => _passwordHasher.Hash(Guid.NewGuid().ToString("N")));
    }

    public async Task<RegisterResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var username = (request.Username ?? string.Empty).Trim();

        if (await _users.ExistsAsync(username, cancellationToken))
        {
            _logger.LogInformation("Registration rejected: username {Username} already exists", username);
            throw new ConflictException("Username is already taken.");
        }

        var now = _clock.UtcNow;
        var passwordHash = _passwordHasher.Hash(request.Password!);
        var user = User.Create(username, passwordHash, now);

        await _users.AddAsync(user, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("User {UserId} registered", user.Id);
        return new RegisterResponse(user.Id, user.Username, user.CreatedAt);
    }

    public async Task<TokenResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var username = (request.Username ?? string.Empty).Trim();
        var user = await _users.GetByUsernameAsync(username, cancellationToken);

        if (user is null)
        {
            // Burn a comparable amount of CPU so the timing does not reveal whether the
            // username exists, then return the exact same error as a wrong password.
            _passwordHasher.Verify(request.Password ?? string.Empty, _dummyHash.Value);
            _logger.LogWarning("Login failed for unknown username {Username}", username);
            throw new AuthenticationFailedException();
        }

        if (!_passwordHasher.Verify(request.Password ?? string.Empty, user.PasswordHash))
        {
            _logger.LogWarning("Login failed for user {UserId}: invalid password", user.Id);
            throw new AuthenticationFailedException();
        }

        var tokens = await IssueTokensAsync(user, cancellationToken);
        _logger.LogInformation("User {UserId} logged in", user.Id);
        return tokens;
    }

    public async Task<TokenResponse> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken = default)
    {
        var rawToken = request.RefreshToken ?? string.Empty;
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            throw new AuthenticationFailedException("Invalid refresh token.");
        }

        var hash = _tokenService.HashRefreshToken(rawToken);
        var stored = await _refreshTokens.GetByHashAsync(hash, cancellationToken);

        if (stored is null)
        {
            _logger.LogWarning("Refresh rejected: token not found");
            throw new AuthenticationFailedException("Invalid refresh token.");
        }

        var now = _clock.UtcNow;

        // Reuse of an already rotated/revoked token is treated as a compromise: revoke the
        // whole family so a stolen token cannot keep the session alive.
        if (stored.IsRevoked)
        {
            await _refreshTokens.RevokeAllForUserAsync(stored.UserId, now, "Refresh token reuse detected", cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            _logger.LogWarning("Refresh token reuse detected for user {UserId}; all tokens revoked", stored.UserId);
            throw new AuthenticationFailedException("Invalid refresh token.");
        }

        if (stored.IsExpired(now))
        {
            stored.Revoke(now, "Expired");
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            _logger.LogWarning("Refresh rejected: token expired for user {UserId}", stored.UserId);
            throw new AuthenticationFailedException("Invalid refresh token.");
        }

        var user = await _users.GetByIdAsync(stored.UserId, cancellationToken);
        if (user is null)
        {
            throw new AuthenticationFailedException("Invalid refresh token.");
        }

        var newRawToken = _tokenService.CreateRefreshToken();
        var newHash = _tokenService.HashRefreshToken(newRawToken);

        stored.Revoke(now, "Rotated", newHash);
        var newRefreshToken = RefreshToken.Issue(user.Id, newHash, now, _tokenService.RefreshTokenLifetime);
        await _refreshTokens.AddAsync(newRefreshToken, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var (accessToken, expiresAt) = _tokenService.CreateAccessToken(user);
        _logger.LogInformation("Access token refreshed for user {UserId}", user.Id);

        return BuildResponse(accessToken, expiresAt, newRawToken, newRefreshToken.ExpiresAt, now);
    }

    public async Task LogoutAsync(LogoutRequest request, CancellationToken cancellationToken = default)
    {
        var rawToken = request.RefreshToken ?? string.Empty;
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            // Idempotent: nothing to revoke, but the caller is already logged out.
            return;
        }

        var hash = _tokenService.HashRefreshToken(rawToken);
        var stored = await _refreshTokens.GetByHashAsync(hash, cancellationToken);

        if (stored is null || stored.IsRevoked)
        {
            return;
        }

        stored.Revoke(_clock.UtcNow, "Logout");
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("User {UserId} logged out", stored.UserId);
    }

    private async Task<TokenResponse> IssueTokensAsync(User user, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var (accessToken, expiresAt) = _tokenService.CreateAccessToken(user);

        var rawRefreshToken = _tokenService.CreateRefreshToken();
        var refreshToken = RefreshToken.Issue(
            user.Id,
            _tokenService.HashRefreshToken(rawRefreshToken),
            now,
            _tokenService.RefreshTokenLifetime);

        await _refreshTokens.AddAsync(refreshToken, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return BuildResponse(accessToken, expiresAt, rawRefreshToken, refreshToken.ExpiresAt, now);
    }

    private static TokenResponse BuildResponse(
        string accessToken,
        DateTime accessTokenExpiresAt,
        string refreshToken,
        DateTime refreshTokenExpiresAt,
        DateTime now) =>
        new(
            accessToken,
            refreshToken,
            "Bearer",
            accessTokenExpiresAt,
            Math.Max(0, (int)Math.Round((accessTokenExpiresAt - now).TotalSeconds)),
            refreshTokenExpiresAt);
}
