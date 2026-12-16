using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.Tokens;
using Sequis.Insurance.Application.DTOs;

namespace Sequis.Insurance.IntegrationTests;

/// <summary>
/// JWT protection of the nine application/image endpoints, token tampering, refresh-token
/// misuse and the dashboard authorization policy.
/// </summary>
public class SecurityTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public SecurityTests(ApiFactory factory) => _factory = factory;

    private static readonly Guid AnyId = Guid.NewGuid();

    /// <summary>The nine endpoints that must reject unauthenticated callers.</summary>
    public static TheoryData<string, string> ProtectedEndpoints => new()
    {
        { "POST", "/api/applications" },
        { "GET", "/api/applications" },
        { "GET", $"/api/applications/{AnyId}" },
        { "PUT", $"/api/applications/{AnyId}" },
        { "DELETE", $"/api/applications/{AnyId}" },
        { "POST", $"/api/applications/{AnyId}/images" },
        { "GET", $"/api/applications/{AnyId}/images" },
        { "GET", $"/api/images/{AnyId}" },
        { "DELETE", $"/api/images/{AnyId}" }
    };

    [Theory]
    [MemberData(nameof(ProtectedEndpoints))]
    public async Task ProtectedEndpoint_WithoutToken_Returns401(string method, string url)
    {
        using var client = _factory.CreateAnonymousClient();
        using var request = BuildRequest(method, url);
        using var response = await client.SendAsync(request);

        var problem = await TestSupport.AssertProblemAsync(response, StatusCodes.Status401Unauthorized);
        Assert.Equal("Unauthorized.", problem.GetProperty("title").GetString());
    }

    [Theory]
    [MemberData(nameof(ProtectedEndpoints))]
    public async Task ProtectedEndpoint_WithTamperedSignature_Returns401(string method, string url)
    {
        var tokens = await _factory.RegisterAndLoginAsync();
        var parts = tokens.AccessToken.Split('.');

        // Flip the last character of the signature.
        var last = parts[2][^1];
        var replacement = last == 'A' ? 'B' : 'A';
        var tampered = $"{parts[0]}.{parts[1]}.{parts[2][..^1]}{replacement}";

        using var client = _factory.CreateClientWithToken(tampered);
        using var request = BuildRequest(method, url);
        using var response = await client.SendAsync(request);

        await TestSupport.AssertProblemAsync(response, StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task RefreshTokenUsedAsAccessToken_Returns401()
    {
        var tokens = await _factory.RegisterAndLoginAsync();
        using var client = _factory.CreateClientWithToken(tokens.RefreshToken);

        using var response = await client.GetAsync("/api/applications");
        await TestSupport.AssertProblemAsync(response, StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task ExpiredAccessToken_Returns401()
    {
        var tokens = await _factory.RegisterAndLoginAsync();
        var expired = ForgeToken(
            subject: Guid.NewGuid().ToString(),
            username: "expired_user",
            role: "User",
            tokenType: "access",
            expires: DateTime.UtcNow.AddHours(-2),
            signingKey: ApiFactory.SigningKey);

        using var client = _factory.CreateClientWithToken(expired);
        using var response = await client.GetAsync("/api/applications");

        await TestSupport.AssertProblemAsync(response, StatusCodes.Status401Unauthorized);
        Assert.False(string.IsNullOrWhiteSpace(tokens.AccessToken));
    }

    [Fact]
    public async Task TokenSignedWithAnotherKey_Returns401()
    {
        var forged = ForgeToken(
            subject: Guid.NewGuid().ToString(),
            username: "forged",
            role: "Admin",
            tokenType: "access",
            expires: DateTime.UtcNow.AddMinutes(30),
            signingKey: "a-completely-different-signing-key-0123456789");

        using var client = _factory.CreateClientWithToken(forged);
        using var response = await client.GetAsync("/api/applications");

        await TestSupport.AssertProblemAsync(response, StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task TokenWithWrongIssuer_Returns401()
    {
        var forged = ForgeToken(
            subject: Guid.NewGuid().ToString(),
            username: "wrong-issuer",
            role: "Admin",
            tokenType: "access",
            expires: DateTime.UtcNow.AddMinutes(30),
            signingKey: ApiFactory.SigningKey,
            issuer: "some-other-issuer");

        using var client = _factory.CreateClientWithToken(forged);
        using var response = await client.GetAsync("/api/applications");

        await TestSupport.AssertProblemAsync(response, StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task TokenWithRefreshTokenTypeClaim_Returns401()
    {
        // Even when correctly signed, a token whose token_type is not "access" is refused.
        var forged = ForgeToken(
            subject: Guid.NewGuid().ToString(),
            username: "refresh-type",
            role: "Admin",
            tokenType: "refresh",
            expires: DateTime.UtcNow.AddMinutes(30),
            signingKey: ApiFactory.SigningKey);

        using var client = _factory.CreateClientWithToken(forged);
        using var response = await client.GetAsync("/api/applications");

        await TestSupport.AssertProblemAsync(response, StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task MalformedAuthorizationHeader_Returns401()
    {
        using var client = _factory.CreateAnonymousClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "Bearer not-a-jwt");

        using var response = await client.GetAsync("/api/applications");
        await TestSupport.AssertProblemAsync(response, StatusCodes.Status401Unauthorized);
    }

    [Fact]
    public async Task ValidAccessToken_AllowsAccess()
    {
        var tokens = await _factory.RegisterAndLoginAsync();
        using var client = _factory.CreateClientWithToken(tokens.AccessToken);

        using var response = await client.GetAsync("/api/applications");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ------------------------------------------------------------------
    // Dashboard authorization policy
    // ------------------------------------------------------------------

    [Fact]
    public async Task Dashboard_IsPubliclyReadable()
    {
        using var client = _factory.CreateAnonymousClient();

        using var summary = await client.GetAsync("/api/dashboard/summary");
        Assert.Equal(HttpStatusCode.OK, summary.StatusCode);

        using var applications = await client.GetAsync("/api/dashboard/applications");
        Assert.Equal(HttpStatusCode.OK, applications.StatusCode);

        using var combined = await client.GetAsync("/api/dashboard");
        Assert.Equal(HttpStatusCode.OK, combined.StatusCode);
    }

    [Fact]
    public async Task Dashboard_WithRegularUserToken_Returns403()
    {
        var tokens = await _factory.RegisterAndLoginAsync();
        using var client = _factory.CreateClientWithToken(tokens.AccessToken);

        using var response = await client.GetAsync("/api/dashboard/summary");
        var problem = await TestSupport.AssertProblemAsync(response, StatusCodes.Status403Forbidden);
        Assert.Equal("Forbidden.", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Dashboard_WithAdminToken_Returns200()
    {
        using var client = await _factory.CreateAdminClientAsync();

        using var response = await client.GetAsync("/api/dashboard/summary");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private static HttpRequestMessage BuildRequest(string method, string url)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url);

        if (method is "POST" or "PUT")
        {
            if (url.Contains("/images", StringComparison.Ordinal))
            {
                // Empty multipart body: the 401 must win over the 400 for a missing file.
                request.Content = new MultipartFormDataContent();
            }
            else
            {
                request.Content = JsonContent.Create(new
                {
                    applicationNumber = ApiFactory.NewApplicationNumber(),
                    customerName = "Test",
                    productCode = "LIFE-01",
                    premium = 100m
                });
            }
        }

        return request;
    }

    private static string ForgeToken(
        string subject,
        string username,
        string role,
        string tokenType,
        DateTime expires,
        string signingKey,
        string issuer = "sequis-insurance-api",
        string audience = "sequis-insurance-client")
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, subject),
                new Claim(JwtRegisteredClaimNames.UniqueName, username),
                new Claim("token_type", tokenType),
                new Claim("role", role)
            },
            notBefore: expires.AddMinutes(-30),
            expires: expires,
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
