using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Sequis.Insurance.Application.DTOs;

namespace Sequis.Insurance.IntegrationTests;

/// <summary>Part 5: the public dashboard (summary counters and the paginated table).</summary>
public class DashboardEndpointTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    private readonly HttpClient _client;

    public DashboardEndpointTests(ApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateAdminClientAsync().GetAwaiter().GetResult();
    }

    [Fact]
    public async Task Summary_IsPublic_AndExposesEveryCounter()
    {
        using var anonymous = _factory.CreateAnonymousClient();

        using var response = await anonymous.GetAsync("/api/dashboard/summary");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.ReadJsonAsync();
        foreach (var name in new[] { "totalApplications", "submitted", "underwriting", "approved", "rejected" })
        {
            Assert.True(json.TryGetProperty(name, out var value), $"summary must contain '{name}'.");
            Assert.Equal(JsonValueKind.Number, value.ValueKind);
            Assert.True(value.GetInt32() >= 0);
        }

        // The counters must be mutually consistent, not hard-coded.
        var total = json.GetProperty("totalApplications").GetInt32();
        var sum = json.GetProperty("submitted").GetInt32()
                  + json.GetProperty("underwriting").GetInt32()
                  + json.GetProperty("approved").GetInt32()
                  + json.GetProperty("rejected").GetInt32();
        Assert.Equal(total, sum);
    }

    [Fact]
    public async Task Summary_ReflectsNewlyCreatedApplications()
    {
        using var anonymous = _factory.CreateAnonymousClient();

        var before = await anonymous.GetAsync("/api/dashboard/summary");
        var beforeJson = await before.ReadJsonAsync();
        var beforeTotal = beforeJson.GetProperty("totalApplications").GetInt32();
        var beforeSubmitted = beforeJson.GetProperty("submitted").GetInt32();

        await TestSupport.CreateApplicationAsync(_client);
        await TestSupport.CreateApplicationAsync(_client);

        using var after = await anonymous.GetAsync("/api/dashboard/summary");
        var afterJson = await after.ReadJsonAsync();

        Assert.Equal(beforeTotal + 2, afterJson.GetProperty("totalApplications").GetInt32());
        Assert.Equal(beforeSubmitted + 2, afterJson.GetProperty("submitted").GetInt32());
    }

    [Fact]
    public async Task Summary_CountsApprovedApplications()
    {
        using var anonymous = _factory.CreateAnonymousClient();

        var before = await anonymous.GetAsync("/api/dashboard/summary");
        var beforeApproved = (await before.ReadJsonAsync()).GetProperty("approved").GetInt32();

        var application = await TestSupport.CreateApplicationAsync(_client);
        foreach (var status in new[] { "Underwriting", "Approved" })
        {
            using var move = await _client.PutJsonAsync($"/api/applications/{application.Id}", new UpdateApplicationRequest(application.ApplicationNumber, application.CustomerName, application.ProductCode, application.Premium, status));
            Assert.Equal(HttpStatusCode.OK, move.StatusCode);
        }

        using var after = await anonymous.GetAsync("/api/dashboard/summary");
        var afterApproved = (await after.ReadJsonAsync()).GetProperty("approved").GetInt32();

        Assert.Equal(beforeApproved + 1, afterApproved);
    }

    [Fact]
    public async Task Applications_ReturnTheSevenDashboardColumns()
    {
        await TestSupport.CreateApplicationAsync(_client);

        using var anonymous = _factory.CreateAnonymousClient();
        using var response = await anonymous.GetAsync("/api/dashboard/applications?pageSize=1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.ReadJsonAsync();
        var row = json.GetProperty("data").EnumerateArray().First();

        // The dashboard table shows: number, customer, product, premium, status, created, updated.
        Assert.True(row.TryGetProperty("applicationNumber", out _));
        Assert.True(row.TryGetProperty("customerName", out _));
        Assert.True(row.TryGetProperty("productCode", out _));
        Assert.True(row.TryGetProperty("premium", out _));
        Assert.True(row.TryGetProperty("status", out _));
        Assert.True(row.TryGetProperty("createdAt", out _));
        Assert.True(row.TryGetProperty("id", out _));
    }

    [Fact]
    public async Task Applications_SupportStatusFiltering()
    {
        using var anonymous = _factory.CreateAnonymousClient();

        using var response = await anonymous.GetAsync("/api/dashboard/applications?status=Approved&pageSize=100");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.ReadJsonAsync();
        var statuses = json.GetProperty("data").EnumerateArray()
            .Select(x => x.GetProperty("status").GetString())
            .Distinct()
            .ToArray();

        Assert.All(statuses, status => Assert.Equal("Approved", status));
    }

    [Fact]
    public async Task Applications_DefaultSortIsCreatedAtDescending()
    {
        using var anonymous = _factory.CreateAnonymousClient();

        using var response = await anonymous.GetAsync("/api/dashboard/applications?pageSize=20");
        var json = await response.ReadJsonAsync();

        var dates = json.GetProperty("data").EnumerateArray()
            .Select(x => x.GetProperty("createdAt").GetDateTime())
            .ToArray();

        Assert.Equal(dates.OrderByDescending(x => x), dates);
    }

    [Fact]
    public async Task Applications_ArePaginated()
    {
        using var anonymous = _factory.CreateAnonymousClient();

        using var response = await anonymous.GetAsync("/api/dashboard/applications?page=1&pageSize=2");
        var json = await response.ReadJsonAsync();

        Assert.Equal(1, json.GetProperty("page").GetInt32());
        Assert.Equal(2, json.GetProperty("pageSize").GetInt32());
        Assert.True(json.GetProperty("data").GetArrayLength() <= 2);
    }

    [Theory]
    [InlineData("page=0", "page")]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("pageSize=101", "pageSize")]
    [InlineData("status=Nope", "status")]
    [InlineData("sort=premium desc", "sort")]
    public async Task Applications_InvalidQueryParameters_Return400(string query, string field)
    {
        using var anonymous = _factory.CreateAnonymousClient();
        using var response = await anonymous.GetAsync($"/api/dashboard/applications?{query}");

        await TestSupport.AssertValidationProblemAsync(response, field);
    }

    [Fact]
    public async Task CombinedEndpoint_ReturnsSummaryAndPage()
    {
        using var anonymous = _factory.CreateAnonymousClient();

        using var response = await anonymous.GetAsync("/api/dashboard?pageSize=3");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.ReadJsonAsync();
        Assert.True(json.TryGetProperty("summary", out var summary));
        Assert.True(summary.TryGetProperty("totalApplications", out _));

        Assert.True(json.TryGetProperty("applications", out var applications));
        Assert.True(applications.TryGetProperty("data", out var data));
        Assert.Equal(JsonValueKind.Array, data.ValueKind);
        Assert.True(data.GetArrayLength() <= 3);
    }

    [Fact]
    public async Task Summary_IsNotHardCoded_OnAFreshDatabase()
    {
        // A brand new factory points at a brand new database, so every counter starts at zero.
        using var factory = new ApiFactory();
        using var client = factory.CreateAnonymousClient();

        using var response = await client.GetAsync("/api/dashboard/summary");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.ReadJsonAsync();
        Assert.Equal(0, json.GetProperty("totalApplications").GetInt32());
        Assert.Equal(0, json.GetProperty("submitted").GetInt32());
        Assert.Equal(0, json.GetProperty("underwriting").GetInt32());
        Assert.Equal(0, json.GetProperty("approved").GetInt32());
        Assert.Equal(0, json.GetProperty("rejected").GetInt32());

        using var applications = await client.GetAsync("/api/dashboard/applications");
        var list = await applications.ReadJsonAsync();
        Assert.Empty(list.GetProperty("data").EnumerateArray());
    }

    [Fact]
    public async Task Dashboard_DoesNotExposeTheRawImageBinary()
    {
        using var anonymous = _factory.CreateAnonymousClient();
        using var response = await anonymous.GetAsync("/api/dashboard/applications?pageSize=5");
        var raw = await response.ReadRawAsync();

        Assert.DoesNotContain("imageData", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("passwordHash", raw, StringComparison.OrdinalIgnoreCase);
    }
}
