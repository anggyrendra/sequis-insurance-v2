using Sequis.Insurance.Domain.Common;

namespace Sequis.Insurance.Domain.Entities;

/// <summary>
/// Opaque, long-lived refresh token. Only a SHA-256 hash of the raw token is stored so a
/// database leak does not expose usable credentials. Tokens are rotated on every use and
/// reuse of an already rotated token revokes the whole token family for that user.
/// </summary>
public class RefreshToken : Entity
{
    public Guid UserId { get; private set; }

    public User? User { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public DateTime ExpiresAt { get; private set; }

    public DateTime? RevokedAt { get; private set; }

    public string? ReplacedByTokenHash { get; private set; }

    public string? RevokedReason { get; private set; }

    public bool IsExpired(DateTime utcNow) => utcNow >= ExpiresAt;

    public bool IsRevoked => RevokedAt.HasValue;

    public bool IsActive(DateTime utcNow) => !IsRevoked && !IsExpired(utcNow);

    private RefreshToken()
    {
    }

    public static RefreshToken Issue(Guid userId, string tokenHash, DateTime utcNow, TimeSpan lifetime)
    {
        var token = new RefreshToken
        {
            UserId = userId,
            TokenHash = tokenHash,
            ExpiresAt = utcNow.Add(lifetime)
        };
        token.SetCreatedAt(utcNow);
        return token;
    }

    public void Revoke(DateTime utcNow, string reason, string? replacedByTokenHash = null)
    {
        if (IsRevoked)
        {
            return;
        }

        RevokedAt = utcNow;
        RevokedReason = reason;
        ReplacedByTokenHash = replacedByTokenHash;
        SetUpdatedAt(utcNow);
    }
}
