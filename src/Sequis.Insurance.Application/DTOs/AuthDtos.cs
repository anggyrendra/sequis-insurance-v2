namespace Sequis.Insurance.Application.DTOs;

public record RegisterRequest(string? Username, string? Password);

public record RegisterResponse(Guid Id, string Username, DateTime CreatedAt);

public record LoginRequest(string? Username, string? Password);

/// <summary>
/// Returned by login and refresh. <see cref="ExpiresAt"/> and <see cref="ExpiresIn"/> both
/// describe the access token lifetime (ISO-8601 UTC / seconds).
/// </summary>
public record TokenResponse(
    string AccessToken,
    string RefreshToken,
    string TokenType,
    DateTime ExpiresAt,
    int ExpiresIn,
    DateTime RefreshTokenExpiresAt);

public record RefreshRequest(string? RefreshToken);

public record LogoutRequest(string? RefreshToken);
