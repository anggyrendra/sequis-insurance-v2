using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Sequis.Insurance.Application.DTOs;

namespace Sequis.Insurance.IntegrationTests;

/// <summary>Endpoints 1-4: register, login, refresh and logout.</summary>
public class AuthEndpointTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public AuthEndpointTests(ApiFactory factory) => _factory = factory;

    // ------------------------------------------------------------------
    // 1. POST /api/auth/register
    // ------------------------------------------------------------------

    [Fact]
    public async Task Register_Returns201_WithIdAndUsername_AndNoTokens()
    {
        using var client = _factory.CreateAnonymousClient();
        var username = ApiFactory.NewUsername();

        using var response = await client.PostJsonAsync("/api/auth/register", new RegisterRequest(username, "Secret123"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var json = await response.ReadJsonAsync();
        Assert.True(Guid.TryParse(json.GetProperty("id").GetString(), out _), "id must be a UUID.");
        Assert.Equal(username, json.GetProperty("username").GetString());
        Assert.True(json.TryGetProperty("createdAt", out var createdAt));

        // No tokens may leak out of the registration endpoint.
        Assert.False(json.TryGetProperty("accessToken", out _));
        Assert.False(json.TryGetProperty("refreshToken", out _));

        // createdAt must be ISO-8601 in UTC ("Z" suffix).
        var raw = createdAt.GetString()!;
        Assert.EndsWith("Z", raw);
        Assert.True(DateTimeOffset.TryParse(raw, out var parsed));
        Assert.Equal(TimeSpan.Zero, parsed.Offset);
    }

    [Fact]
    public async Task Register_DuplicateUsername_Returns409()
    {
        using var client = _factory.CreateAnonymousClient();
        var username = ApiFactory.NewUsername();

        using var first = await client.PostJsonAsync("/api/auth/register", new RegisterRequest(username, "Secret123"));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        // Case-insensitive uniqueness: "USER_X" and "user_x" are the same account.
        using var second = await client.PostJsonAsync("/api/auth/register", new RegisterRequest(username.ToUpperInvariant(), "Secret123"));

        var problem = await TestSupport.AssertProblemAsync(second, StatusCodes.Status409Conflict);
        Assert.Contains("already", problem.GetProperty("detail").GetString()!, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("", "Secret123", "username")]
    [InlineData("ab", "Secret123", "username")]
    [InlineData("bad name!", "Secret123", "username")]
    [InlineData("valid_name", "", "password")]
    [InlineData("valid_name", "short1", "password")]
    [InlineData("valid_name", "allletters", "password")]
    [InlineData("valid_name", "12345678", "password")]
    public async Task Register_InvalidPayload_Returns400WithErrorsObject(string username, string password, string field)
    {
        using var client = _factory.CreateAnonymousClient();

        using var response = await client.PostJsonAsync("/api/auth/register", new RegisterRequest(username, password));

        await TestSupport.AssertValidationProblemAsync(response, field);
    }

    [Fact]
    public async Task Register_WeakPassword_MessageMentionsTheRule()
    {
        using var client = _factory.CreateAnonymousClient();

        using var response = await client.PostJsonAsync("/api/auth/register", new RegisterRequest(ApiFactory.NewUsername(), "onlyletters"));

        var errors = await TestSupport.AssertValidationProblemAsync(response, "password");
        var messages = errors.GetProperty("password").EnumerateArray()
            .Select(x => x.GetString()!)
            .ToArray();

        Assert.Contains(messages, m => m.Contains("digit", StringComparison.OrdinalIgnoreCase));
    }

    // ------------------------------------------------------------------
    // 2. POST /api/auth/login
    // ------------------------------------------------------------------

    [Fact]
    public async Task Login_ValidCredentials_ReturnsTokens()
    {
        using var client = _factory.CreateAnonymousClient();
        var username = ApiFactory.NewUsername();

        using var register = await client.PostJsonAsync("/api/auth/register", new RegisterRequest(username, "Secret123"));
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        using var response = await client.PostJsonAsync("/api/auth/login", new LoginRequest(username, "Secret123"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var tokens = await response.ReadAsync<TokenResponse>();
        Assert.False(string.IsNullOrWhiteSpace(tokens.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(tokens.RefreshToken));
        Assert.Equal("Bearer", tokens.TokenType);
        Assert.True(tokens.ExpiresIn > 0);
        Assert.True(tokens.ExpiresAt > DateTime.UtcNow);
        Assert.True(tokens.RefreshTokenExpiresAt > tokens.ExpiresAt);
        Assert.Equal(3, tokens.AccessToken.Split('.').Length); // a real JWT
    }

    [Fact]
    public async Task Login_WrongPasswordAndUnknownUser_ReturnByteIdenticalResponses()
    {
        using var client = _factory.CreateAnonymousClient();
        var username = ApiFactory.NewUsername();

        using var register = await client.PostJsonAsync("/api/auth/register", new RegisterRequest(username, "Secret123"));
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        using var wrongPassword = await client.PostJsonAsync("/api/auth/login", new LoginRequest(username, "Wrong12345"));

        using var unknownUser = await client.PostJsonAsync("/api/auth/login", new LoginRequest("does_not_exist_" + Guid.NewGuid().ToString("N")[..8], "Wrong12345"));

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownUser.StatusCode);

        var first = await wrongPassword.ReadRawAsync();
        var second = await unknownUser.ReadRawAsync();

        // The bodies must not differ in any way, otherwise the endpoint enumerates accounts.
        Assert.Equal(first, second);

        // The correlation id travels in a header instead of the body for 401 responses.
        Assert.True(wrongPassword.Headers.Contains("X-Trace-Id"));
        Assert.DoesNotContain("traceId", first, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_MissingCredentials_Returns400()
    {
        using var client = _factory.CreateAnonymousClient();

        using var response = await client.PostJsonAsync("/api/auth/login", new LoginRequest("", ""));

        var errors = await TestSupport.AssertValidationProblemAsync(response, "username");
        Assert.True(errors.TryGetProperty("password", out _));
    }

    // ------------------------------------------------------------------
    // 3. POST /api/auth/refresh
    // ------------------------------------------------------------------

    [Fact]
    public async Task Refresh_RotatesTheToken_AndInvalidatesTheOldOne()
    {
        using var client = _factory.CreateAnonymousClient();
        var tokens = await _factory.RegisterAndLoginAsync();

        using var first = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest(tokens.RefreshToken));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var rotated = await first.ReadAsync<TokenResponse>();

        Assert.NotEqual(tokens.RefreshToken, rotated.RefreshToken);
        Assert.NotEqual(tokens.AccessToken, rotated.AccessToken);

        // The new refresh token works.
        using var second = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest(rotated.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        // The already-rotated token is rejected.
        using var reuse = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest(tokens.RefreshToken));
        await TestSupport.AssertProblemAsync(reuse, StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task Refresh_ReusingARotatedToken_RevokesEveryTokenOfThatUser()
    {
        using var client = _factory.CreateAnonymousClient();
        var tokens = await _factory.RegisterAndLoginAsync();

        using var rotate = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest(tokens.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, rotate.StatusCode);
        var rotated = await rotate.ReadAsync<TokenResponse>();

        // Replay the original token: this is treated as theft.
        using var replay = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest(tokens.RefreshToken));
        await TestSupport.AssertProblemAsync(replay, StatusCodes.Status401Unauthorized);

        // ... so the legitimate, still-unused token is revoked as well.
        using var afterwards = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest(rotated.RefreshToken));
        await TestSupport.AssertProblemAsync(afterwards, StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task Refresh_UnknownToken_Returns401()
    {
        using var client = _factory.CreateAnonymousClient();

        using var response = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest("this-token-does-not-exist"));

        await TestSupport.AssertProblemAsync(response, StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task Refresh_MissingToken_Returns400()
    {
        using var client = _factory.CreateAnonymousClient();

        using var response = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest(""));

        await TestSupport.AssertValidationProblemAsync(response, "refreshToken");
    }

    // ------------------------------------------------------------------
    // 4. POST /api/auth/logout
    // ------------------------------------------------------------------

    [Fact]
    public async Task Logout_RevokesTheRefreshToken_AndIsIdempotent()
    {
        using var client = _factory.CreateAnonymousClient();
        var tokens = await _factory.RegisterAndLoginAsync();

        using var first = await client.PostJsonAsync("/api/auth/logout", new LogoutRequest(tokens.RefreshToken));
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);

        // Calling it again is not an error.
        using var second = await client.PostJsonAsync("/api/auth/logout", new LogoutRequest(tokens.RefreshToken));
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);

        // An unknown token is also accepted (nothing to revoke).
        using var unknown = await client.PostJsonAsync("/api/auth/logout", new LogoutRequest("unknown-token"));
        Assert.Equal(HttpStatusCode.NoContent, unknown.StatusCode);

        // The revoked token can no longer be refreshed.
        using var refresh = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest(tokens.RefreshToken));
        await TestSupport.AssertProblemAsync(refresh, StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task Logout_DoesNotInvalidateTheAccessToken()
    {
        // Logout only revokes the refresh token; the short-lived access token stays valid
        // until it expires, which is the documented behaviour of stateless JWT access tokens.
        var tokens = await _factory.RegisterAndLoginAsync();
        using var client = _factory.CreateClientWithToken(tokens.AccessToken);

        using var logout = await client.PostJsonAsync("/api/auth/logout", new LogoutRequest(tokens.RefreshToken));
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        using var list = await client.GetAsync("/api/applications");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
    }
}
