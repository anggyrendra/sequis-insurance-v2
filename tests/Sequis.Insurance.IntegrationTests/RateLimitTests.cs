using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Sequis.Insurance.Application.DTOs;

namespace Sequis.Insurance.IntegrationTests;

/// <summary>
/// Brute-force protection. Uses its own host with deliberately tiny limits so the fixed window
/// can be exercised without slowing the rest of the suite down.
/// </summary>
public class RateLimitTests : IClassFixture<RateLimitTests.LowLimitFactory>
{
    public sealed class LowLimitFactory : ApiFactory
    {
        protected override IReadOnlyDictionary<string, string?> ConfigurationOverrides
        {
            get
            {
                var overrides = new Dictionary<string, string?>(base.ConfigurationOverrides)
                {
                    ["RateLimiting:Register:PermitLimit"] = "3",
                    ["RateLimiting:Register:WindowSeconds"] = "60",
                    ["RateLimiting:Login:PermitLimit"] = "2",
                    ["RateLimiting:Login:WindowSeconds"] = "60",
                    ["RateLimiting:Refresh:PermitLimit"] = "2",
                    ["RateLimiting:Refresh:WindowSeconds"] = "60"
                };

                return overrides;
            }
        }
    }

    private readonly LowLimitFactory _factory;

    public RateLimitTests(LowLimitFactory factory) => _factory = factory;

    [Fact]
    public async Task Register_AfterTooManyAttempts_Returns429()
    {
        using var client = _factory.CreateAnonymousClient();

        // The first three requests are processed normally (201 Created).
        for (var i = 0; i < 3; i++)
        {
            using var allowed = await client.PostJsonAsync("/api/auth/register", new RegisterRequest(ApiFactory.NewUsername(), "Secret123"));
            Assert.Equal(HttpStatusCode.Created, allowed.StatusCode);
        }

        // The fourth one is rejected by the fixed-window limiter.
        using var rejected = await client.PostJsonAsync("/api/auth/register", new RegisterRequest(ApiFactory.NewUsername(), "Secret123"));

        var problem = await TestSupport.AssertProblemAsync(rejected, StatusCodes.Status429TooManyRequests);
        Assert.Equal("Too many requests.", problem.GetProperty("title").GetString());
        Assert.True(rejected.Headers.Contains("Retry-After"), "A 429 must advertise Retry-After.");
    }

    [Fact]
    public async Task Login_AfterTooManyAttempts_Returns429()
    {
        using var client = _factory.CreateAnonymousClient();

        for (var i = 0; i < 2; i++)
        {
            using var attempt = await client.PostJsonAsync("/api/auth/login", new LoginRequest("someone", "Wrong12345"));
            Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);
        }

        using var rejected = await client.PostJsonAsync("/api/auth/login", new LoginRequest("someone", "Wrong12345"));

        await TestSupport.AssertProblemAsync(rejected, StatusCodes.Status429TooManyRequests);
    }

    [Fact]
    public async Task Refresh_AfterTooManyAttempts_Returns429()
    {
        using var client = _factory.CreateAnonymousClient();

        for (var i = 0; i < 2; i++)
        {
            using var attempt = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest("unknown-token"));
            Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);
        }

        using var rejected = await client.PostJsonAsync("/api/auth/refresh", new RefreshRequest("unknown-token"));

        await TestSupport.AssertProblemAsync(rejected, StatusCodes.Status429TooManyRequests);
    }

    [Fact]
    public async Task RateLimiting_DoesNotApplyToThePublicDashboard()
    {
        using var client = _factory.CreateAnonymousClient();

        for (var i = 0; i < 10; i++)
        {
            using var response = await client.GetAsync("/api/dashboard/summary");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }
}
