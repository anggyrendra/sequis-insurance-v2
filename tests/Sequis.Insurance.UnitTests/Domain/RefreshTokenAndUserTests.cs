using Sequis.Insurance.Domain.Entities;

namespace Sequis.Insurance.UnitTests.Domain;

public class RefreshTokenTests
{
    private static readonly DateTime Now = new(2026, 2, 1, 8, 0, 0, DateTimeKind.Utc);
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public void Issue_SetsExpiryFromLifetime()
    {
        var token = RefreshToken.Issue(UserId, "hash", Now, TimeSpan.FromDays(7));

        Assert.Equal(UserId, token.UserId);
        Assert.Equal("hash", token.TokenHash);
        Assert.Equal(Now.AddDays(7), token.ExpiresAt);
        Assert.Equal(Now, token.CreatedAt);
        Assert.False(token.IsRevoked);
        Assert.True(token.IsActive(Now));
    }

    [Fact]
    public void IsExpired_IsTrueAtTheExactExpiryInstant()
    {
        var token = RefreshToken.Issue(UserId, "hash", Now, TimeSpan.FromMinutes(30));

        Assert.False(token.IsExpired(Now.AddMinutes(29)));
        Assert.True(token.IsExpired(token.ExpiresAt));
        Assert.True(token.IsExpired(Now.AddMinutes(31)));
    }

    [Fact]
    public void Revoke_RecordsReasonAndReplacement()
    {
        var token = RefreshToken.Issue(UserId, "hash", Now, TimeSpan.FromDays(7));

        token.Revoke(Now.AddMinutes(1), "Rotated", "new-hash");

        Assert.True(token.IsRevoked);
        Assert.Equal(Now.AddMinutes(1), token.RevokedAt);
        Assert.Equal("Rotated", token.RevokedReason);
        Assert.Equal("new-hash", token.ReplacedByTokenHash);
        Assert.False(token.IsActive(Now.AddMinutes(2)));
    }

    [Fact]
    public void Revoke_IsIdempotentAndKeepsTheFirstRevocation()
    {
        var token = RefreshToken.Issue(UserId, "hash", Now, TimeSpan.FromDays(7));

        token.Revoke(Now.AddMinutes(1), "Rotated", "new-hash");
        token.Revoke(Now.AddMinutes(5), "Logout");

        Assert.Equal(Now.AddMinutes(1), token.RevokedAt);
        Assert.Equal("Rotated", token.RevokedReason);
        Assert.Equal("new-hash", token.ReplacedByTokenHash);
    }
}

public class UserTests
{
    private static readonly DateTime Now = new(2026, 2, 1, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_TrimsUsernameAndStoresNormalizedForm()
    {
        var user = User.Create("  Admin  ", "hash", Now);

        Assert.Equal("Admin", user.Username);
        Assert.Equal("admin", user.UsernameNormalized);
        Assert.Equal("hash", user.PasswordHash);
        Assert.Equal(UserRoles.User, user.Role);
        Assert.Equal(Now, user.CreatedAt);
        Assert.NotEqual(Guid.Empty, user.Id);
    }

    [Fact]
    public void Create_WithExplicitRole_KeepsTheRole()
    {
        var user = User.Create("root", "hash", Now, UserRoles.Admin);

        Assert.Equal(UserRoles.Admin, user.Role);
    }

    [Fact]
    public void Create_WithBlankRole_FallsBackToUser()
    {
        var user = User.Create("root", "hash", Now, "   ");

        Assert.Equal(UserRoles.User, user.Role);
    }

    [Fact]
    public void ChangePassword_UpdatesHashAndUpdatedAt()
    {
        var user = User.Create("admin", "old", Now);

        user.ChangePassword("new", Now.AddDays(1));

        Assert.Equal("new", user.PasswordHash);
        Assert.Equal(Now.AddDays(1), user.UpdatedAt);
    }

    [Fact]
    public void PromoteTo_ChangesTheRole()
    {
        var user = User.Create("admin", "hash", Now);

        user.PromoteTo(UserRoles.Admin, Now.AddDays(1));

        Assert.Equal(UserRoles.Admin, user.Role);
        Assert.Equal(Now.AddDays(1), user.UpdatedAt);
    }
}
