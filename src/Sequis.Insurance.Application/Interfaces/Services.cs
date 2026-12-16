using Sequis.Insurance.Domain.Entities;

namespace Sequis.Insurance.Application.Interfaces;

public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string password, string passwordHash);
}

public interface ITokenService
{
    /// <summary>Creates a signed JWT access token plus its absolute expiry (UTC).</summary>
    (string Token, DateTime ExpiresAt) CreateAccessToken(User user);

    /// <summary>Creates a cryptographically random opaque refresh token (raw value).</summary>
    string CreateRefreshToken();

    /// <summary>Deterministic hash used to persist / look up refresh tokens.</summary>
    string HashRefreshToken(string refreshToken);

    TimeSpan AccessTokenLifetime { get; }

    TimeSpan RefreshTokenLifetime { get; }
}

public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
}

public interface ICurrentUserService
{
    Guid? UserId { get; }

    string? Username { get; }

    string? Role { get; }

    bool IsAuthenticated { get; }
}

public interface IImageValidator
{
    /// <summary>
    /// Validates size and real content (magic bytes). Throws
    /// <see cref="Domain.Exceptions.PayloadTooLargeException"/> or
    /// <see cref="Domain.Exceptions.UnsupportedFileTypeException"/> when invalid.
    /// </summary>
    Task<(byte[] Content, string ContentType)> ValidateAndReadAsync(
        Stream stream,
        string fileName,
        string? declaredContentType,
        long length,
        CancellationToken cancellationToken = default);
}
