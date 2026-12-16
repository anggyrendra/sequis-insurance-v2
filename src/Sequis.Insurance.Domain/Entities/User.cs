using Sequis.Insurance.Domain.Common;

namespace Sequis.Insurance.Domain.Entities;

public static class UserRoles
{
    /// <summary>Regular user created through /api/auth/register.</summary>
    public const string User = "User";

    /// <summary>Privileged user that is also allowed to read the dashboard API.</summary>
    public const string Admin = "Admin";
}

/// <summary>
/// Application user. Only the salted adaptive hash of the password is ever persisted.
/// </summary>
public class User : Entity
{
    public string Username { get; private set; } = string.Empty;

    /// <summary>
    /// Lower-cased version of <see cref="Username"/> used for case-insensitive uniqueness
    /// and lookups. Kept as a separate column so the original casing is preserved.
    /// </summary>
    public string UsernameNormalized { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    public string Role { get; private set; } = UserRoles.User;

    public ICollection<RefreshToken> RefreshTokens { get; private set; } = new List<RefreshToken>();

    private User()
    {
    }

    public static User Create(string username, string passwordHash, DateTime utcNow, string role = UserRoles.User)
    {
        var trimmed = (username ?? string.Empty).Trim();
        var user = new User
        {
            Username = trimmed,
            UsernameNormalized = trimmed.ToLowerInvariant(),
            PasswordHash = passwordHash,
            Role = string.IsNullOrWhiteSpace(role) ? UserRoles.User : role
        };
        user.SetCreatedAt(utcNow);
        return user;
    }

    public void ChangePassword(string passwordHash, DateTime utcNow)
    {
        PasswordHash = passwordHash;
        SetUpdatedAt(utcNow);
    }

    public void PromoteTo(string role, DateTime utcNow)
    {
        Role = role;
        SetUpdatedAt(utcNow);
    }
}
