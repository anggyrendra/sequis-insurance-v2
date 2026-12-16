using Microsoft.Extensions.Logging.Abstractions;
using Sequis.Insurance.Application.DTOs;
using Sequis.Insurance.Application.Services;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Exceptions;
using Sequis.Insurance.UnitTests.Fakes;

namespace Sequis.Insurance.UnitTests.Services;

public class AuthServiceTests
{
    private const string Password = "Admin123!";

    /// <summary>Wires the service under test to in-memory fakes and seeds the reviewer account.</summary>
    private sealed class Harness
    {
        public Harness()
        {
            Clock = new FakeClock();
            Hasher = new FakePasswordHasher();
            Tokens = new FakeTokenService(Clock);
            Users = new InMemoryUserRepository();
            RefreshTokens = new InMemoryRefreshTokenRepository();
            UnitOfWork = new RecordingUnitOfWork();

            Admin = User.Create("admin", Hasher.Hash(Password), Clock.UtcNow, UserRoles.Admin);
            Users.Users.Add(Admin);

            Service = new AuthService(
                Users,
                RefreshTokens,
                UnitOfWork,
                Hasher,
                Tokens,
                Clock,
                NullLogger<AuthService>.Instance);
        }

        public FakeClock Clock { get; }

        public FakePasswordHasher Hasher { get; }

        public FakeTokenService Tokens { get; }

        public InMemoryUserRepository Users { get; }

        public InMemoryRefreshTokenRepository RefreshTokens { get; }

        public RecordingUnitOfWork UnitOfWork { get; }

        public User Admin { get; }

        public AuthService Service { get; }
    }

    // ---------------------------------------------------------------- register

    [Fact]
    public async Task RegisterAsync_CreatesUserWithHashedPassword()
    {
        var harness = new Harness();

        var response = await harness.Service.RegisterAsync(new RegisterRequest("new.user", "Secret123"));

        var stored = Assert.Single(harness.Users.Users.Where(x => x.Username == "new.user"));
        Assert.Equal("new.user", response.Username);
        Assert.Equal(stored.Id, response.Id);
        Assert.Equal(FakePasswordHasher.Prefix + "Secret123", stored.PasswordHash);
        Assert.NotEqual("Secret123", stored.PasswordHash);
        Assert.Equal(UserRoles.User, stored.Role);
        Assert.Equal(1, harness.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task RegisterAsync_TrimsTheUsername()
    {
        var harness = new Harness();

        var response = await harness.Service.RegisterAsync(new RegisterRequest("   spaced   ", "Secret123"));

        Assert.Equal("spaced", response.Username);
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("ADMIN")]
    [InlineData("Admin")]
    public async Task RegisterAsync_WithExistingUsername_ThrowsConflict(string username)
    {
        var harness = new Harness();

        var exception = await Assert.ThrowsAsync<ConflictException>(
            () => harness.Service.RegisterAsync(new RegisterRequest(username, "Secret123")));

        Assert.Equal("Username is already taken.", exception.Message);
        Assert.Single(harness.Users.Users);
        Assert.Equal(0, harness.UnitOfWork.SaveCount);
    }

    // ------------------------------------------------------------------- login

    [Fact]
    public async Task LoginAsync_WithValidCredentials_ReturnsTokens()
    {
        var harness = new Harness();

        var response = await harness.Service.LoginAsync(new LoginRequest("admin", Password));

        Assert.False(string.IsNullOrWhiteSpace(response.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(response.RefreshToken));
        Assert.Equal("Bearer", response.TokenType);
        Assert.Equal(900, response.ExpiresIn);
        Assert.Equal(harness.Clock.UtcNow.AddMinutes(15), response.ExpiresAt);
        Assert.Equal(harness.Clock.UtcNow.AddDays(7), response.RefreshTokenExpiresAt);
    }

    [Fact]
    public async Task LoginAsync_PersistsOnlyTheHashedRefreshToken()
    {
        var harness = new Harness();

        var response = await harness.Service.LoginAsync(new LoginRequest("admin", Password));

        var stored = Assert.Single(harness.RefreshTokens.Tokens);
        Assert.Equal("sha256::" + response.RefreshToken, stored.TokenHash);
        Assert.NotEqual(response.RefreshToken, stored.TokenHash);
        Assert.Equal(harness.Admin.Id, stored.UserId);
        Assert.False(stored.IsRevoked);
    }

    [Fact]
    public async Task LoginAsync_IsCaseInsensitiveOnTheUsername()
    {
        var harness = new Harness();

        var response = await harness.Service.LoginAsync(new LoginRequest("ADMIN", Password));

        Assert.False(string.IsNullOrWhiteSpace(response.AccessToken));
    }

    [Fact]
    public async Task LoginAsync_WithUnknownUser_ThrowsAuthenticationFailed()
    {
        var harness = new Harness();

        var exception = await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => harness.Service.LoginAsync(new LoginRequest("ghost", Password)));

        Assert.Equal("Invalid username or password.", exception.Message);
    }

    [Fact]
    public async Task LoginAsync_WithWrongPassword_ThrowsAuthenticationFailed()
    {
        var harness = new Harness();

        var exception = await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => harness.Service.LoginAsync(new LoginRequest("admin", "Wrong123!")));

        Assert.Equal("Invalid username or password.", exception.Message);
    }

    [Fact]
    public async Task LoginAsync_UnknownUserAndWrongPassword_ProduceIdenticalErrors()
    {
        var harness = new Harness();

        var unknownUser = await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => harness.Service.LoginAsync(new LoginRequest("ghost", Password)));
        var wrongPassword = await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => harness.Service.LoginAsync(new LoginRequest("admin", "Wrong123!")));

        Assert.Equal(wrongPassword.GetType(), unknownUser.GetType());
        Assert.Equal(wrongPassword.Message, unknownUser.Message);
    }

    [Fact]
    public async Task LoginAsync_WithUnknownUser_StillPerformsAHashVerification()
    {
        // Timing equalisation: an unknown user must cost roughly the same as a wrong password,
        // otherwise the endpoint leaks which usernames exist.
        var harness = new Harness();
        var before = harness.Hasher.VerifyCalls;

        await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => harness.Service.LoginAsync(new LoginRequest("ghost", Password)));

        Assert.Equal(before + 1, harness.Hasher.VerifyCalls);
    }

    [Fact]
    public async Task LoginAsync_WithWrongPassword_DoesNotIssueTokens()
    {
        var harness = new Harness();

        await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => harness.Service.LoginAsync(new LoginRequest("admin", "Wrong123!")));

        Assert.Empty(harness.RefreshTokens.Tokens);
    }

    // ----------------------------------------------------------------- refresh

    [Fact]
    public async Task RefreshAsync_WithBlankToken_ThrowsAuthenticationFailed()
    {
        var harness = new Harness();

        var exception = await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => harness.Service.RefreshAsync(new RefreshRequest("   ")));

        Assert.Equal("Invalid refresh token.", exception.Message);
    }

    [Fact]
    public async Task RefreshAsync_WithUnknownToken_ThrowsAuthenticationFailed()
    {
        var harness = new Harness();

        await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => harness.Service.RefreshAsync(new RefreshRequest("never-issued")));
    }

    [Fact]
    public async Task RefreshAsync_RotatesTheToken()
    {
        var harness = new Harness();
        var login = await harness.Service.LoginAsync(new LoginRequest("admin", Password));

        var refreshed = await harness.Service.RefreshAsync(new RefreshRequest(login.RefreshToken));

        Assert.NotEqual(login.RefreshToken, refreshed.RefreshToken);
        Assert.False(string.IsNullOrWhiteSpace(refreshed.AccessToken));

        var oldToken = harness.RefreshTokens.Tokens.Single(x => x.TokenHash == "sha256::" + login.RefreshToken);
        Assert.True(oldToken.IsRevoked);
        Assert.Equal("Rotated", oldToken.RevokedReason);
        Assert.Equal("sha256::" + refreshed.RefreshToken, oldToken.ReplacedByTokenHash);

        var newToken = harness.RefreshTokens.Tokens.Single(x => x.TokenHash == "sha256::" + refreshed.RefreshToken);
        Assert.False(newToken.IsRevoked);
        Assert.Equal(harness.Admin.Id, newToken.UserId);
    }

    [Fact]
    public async Task RefreshAsync_ReusingARotatedToken_RevokesTheWholeFamily()
    {
        var harness = new Harness();
        var login = await harness.Service.LoginAsync(new LoginRequest("admin", Password));
        var refreshed = await harness.Service.RefreshAsync(new RefreshRequest(login.RefreshToken));

        await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => harness.Service.RefreshAsync(new RefreshRequest(login.RefreshToken)));

        Assert.Equal(1, harness.RefreshTokens.RevokeAllCalls);
        Assert.All(harness.RefreshTokens.Tokens, token => Assert.True(token.IsRevoked));

        // The token issued by the legitimate rotation is dead too.
        await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => harness.Service.RefreshAsync(new RefreshRequest(refreshed.RefreshToken)));
    }

    [Fact]
    public async Task RefreshAsync_WithExpiredToken_RevokesItAndThrows()
    {
        var harness = new Harness();
        var login = await harness.Service.LoginAsync(new LoginRequest("admin", Password));

        harness.Clock.Advance(TimeSpan.FromDays(8));

        await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => harness.Service.RefreshAsync(new RefreshRequest(login.RefreshToken)));

        var stored = harness.RefreshTokens.Tokens.Single(x => x.TokenHash == "sha256::" + login.RefreshToken);
        Assert.True(stored.IsRevoked);
        Assert.Equal("Expired", stored.RevokedReason);
    }

    [Fact]
    public async Task RefreshAsync_WhenTheUserNoLongerExists_Throws()
    {
        var harness = new Harness();
        var login = await harness.Service.LoginAsync(new LoginRequest("admin", Password));
        harness.Users.Users.Clear();

        await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => harness.Service.RefreshAsync(new RefreshRequest(login.RefreshToken)));
    }

    // ------------------------------------------------------------------ logout

    [Fact]
    public async Task LogoutAsync_RevokesTheRefreshToken()
    {
        var harness = new Harness();
        var login = await harness.Service.LoginAsync(new LoginRequest("admin", Password));

        await harness.Service.LogoutAsync(new LogoutRequest(login.RefreshToken));

        var stored = harness.RefreshTokens.Tokens.Single();
        Assert.True(stored.IsRevoked);
        Assert.Equal("Logout", stored.RevokedReason);
    }

    [Fact]
    public async Task LogoutAsync_WithBlankToken_IsANoOp()
    {
        var harness = new Harness();

        await harness.Service.LogoutAsync(new LogoutRequest(""));

        Assert.Equal(0, harness.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task LogoutAsync_WithUnknownToken_IsANoOp()
    {
        var harness = new Harness();

        await harness.Service.LogoutAsync(new LogoutRequest("never-issued"));

        Assert.Equal(0, harness.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task LogoutAsync_IsIdempotent()
    {
        var harness = new Harness();
        var login = await harness.Service.LoginAsync(new LoginRequest("admin", Password));

        await harness.Service.LogoutAsync(new LogoutRequest(login.RefreshToken));
        var savesAfterFirst = harness.UnitOfWork.SaveCount;
        await harness.Service.LogoutAsync(new LogoutRequest(login.RefreshToken));

        Assert.Equal(savesAfterFirst, harness.UnitOfWork.SaveCount);
        Assert.True(harness.RefreshTokens.Tokens.Single().IsRevoked);
    }

    [Fact]
    public async Task LogoutAsync_ThenRefresh_IsRejected()
    {
        var harness = new Harness();
        var login = await harness.Service.LoginAsync(new LoginRequest("admin", Password));
        await harness.Service.LogoutAsync(new LogoutRequest(login.RefreshToken));

        await Assert.ThrowsAsync<AuthenticationFailedException>(
            () => harness.Service.RefreshAsync(new RefreshRequest(login.RefreshToken)));
    }
}
