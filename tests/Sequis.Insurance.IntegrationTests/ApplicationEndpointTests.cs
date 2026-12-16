using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Sequis.Insurance.Application.DTOs;

namespace Sequis.Insurance.IntegrationTests;

/// <summary>Endpoints 5-9: application CRUD, pagination, filtering, sorting and conventions.</summary>
public class ApplicationEndpointTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    private readonly HttpClient _client;

    public ApplicationEndpointTests(ApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateAdminClientAsync().GetAwaiter().GetResult();
    }

    // ------------------------------------------------------------------
    // 5. POST /api/applications
    // ------------------------------------------------------------------

    [Fact]
    public async Task Create_Returns201_WithLocationHeader_AndSubmittedStatus()
    {
        var number = ApiFactory.NewApplicationNumber();

        using var response = await _client.PostJsonAsync("/api/applications", new CreateApplicationRequest(number, "  Budi Santoso  ", "LIFE-01", 1250.55m));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        // The Location header may be absolute (built from the request host) or relative; only the
        // path is part of the contract.
        var location = response.Headers.Location?.OriginalString;
        Assert.NotNull(location);
        Assert.EndsWith($"/api/applications/{await ReadIdAsync(response)}", location);

        var json = await response.ReadJsonAsync();
        Assert.True(Guid.TryParse(json.GetProperty("id").GetString(), out _));
        Assert.Equal(number, json.GetProperty("applicationNumber").GetString());
        Assert.Equal("Budi Santoso", json.GetProperty("customerName").GetString()); // trimmed
        Assert.Equal("LIFE-01", json.GetProperty("productCode").GetString());
        Assert.Equal(1250.55m, json.GetProperty("premium").GetDecimal());
        Assert.Equal("Submitted", json.GetProperty("status").GetString());
        Assert.EndsWith("Z", json.GetProperty("createdAt").GetString()!);

        // updatedAt is omitted (null) until the record is modified for the first time.
        Assert.False(json.TryGetProperty("updatedAt", out var updatedAt) && updatedAt.ValueKind != JsonValueKind.Null);
    }

    [Fact]
    public async Task Create_DuplicateApplicationNumber_Returns409()
    {
        var number = ApiFactory.NewApplicationNumber();
        await TestSupport.CreateApplicationAsync(_client, number);

        using var response = await _client.PostJsonAsync("/api/applications", new CreateApplicationRequest(number.ToLowerInvariant(), "Someone Else", "HEALTH-02", 99.99m));

        await TestSupport.AssertProblemAsync(response, StatusCodes.Status409Conflict);
    }

    [Theory]
    [InlineData(null, "Budi", "LIFE-01", 100)]
    [InlineData("APP-X", "", "LIFE-01", 100)]
    [InlineData("APP-X", "Budi", "", 100)]
    [InlineData("APP-X", "Budi", "LIFE-01", 0)]
    [InlineData("APP-X", "Budi", "LIFE-01", -5)]
    [InlineData("APP-X", "Budi", "LIFE-01", 100.123)]
    public async Task Create_InvalidPayload_Returns400(string? number, string customer, string product, decimal premium)
    {
        using var response = await _client.PostJsonAsync("/api/applications", new CreateApplicationRequest(number!, customer, product, premium));

        var json = await TestSupport.AssertProblemAsync(response, StatusCodes.Status400BadRequest);
        Assert.True(json.TryGetProperty("errors", out var errors), "Validation errors must be returned.");
        Assert.True(errors.EnumerateObject().Any());
    }

    [Fact]
    public async Task Create_PremiumWithTwoDecimals_IsAccepted()
    {
        var created = await TestSupport.CreateApplicationAsync(_client, premium: 999.99m);
        Assert.Equal(999.99m, created.Premium);
    }

    // ------------------------------------------------------------------
    // 6. GET /api/applications
    // ------------------------------------------------------------------

    [Fact]
    public async Task GetAll_WrapsTheCollectionInADataArray()
    {
        using var response = await _client.GetAsync("/api/applications");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.ReadJsonAsync();
        Assert.Equal(JsonValueKind.Array, json.GetProperty("data").ValueKind);
        Assert.Equal(1, json.GetProperty("page").GetInt32());
        Assert.Equal(10, json.GetProperty("pageSize").GetInt32());
        Assert.True(json.GetProperty("totalItems").GetInt32() >= 0);
        Assert.True(json.TryGetProperty("totalPages", out _));
        Assert.True(json.TryGetProperty("hasPreviousPage", out _));
        Assert.True(json.TryGetProperty("hasNextPage", out _));
    }

    [Fact]
    public async Task GetAll_EmptyResult_StillReturnsDataArray()
    {
        using var response = await _client.GetAsync("/api/applications?search=zzz-no-such-application-zzz");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.ReadJsonAsync();
        Assert.Equal(JsonValueKind.Array, json.GetProperty("data").ValueKind);
        Assert.Empty(json.GetProperty("data").EnumerateArray());
        Assert.Equal(0, json.GetProperty("totalItems").GetInt32());
    }

    [Fact]
    public async Task GetAll_PaginatesWithTheRequestedPageSize()
    {
        var token = Guid.NewGuid().ToString("N")[..8];
        for (var i = 1; i <= 12; i++)
        {
            await TestSupport.CreateApplicationAsync(_client, $"PG-{token}-{i:D2}");
        }

        using var page2 = await _client.GetAsync($"/api/applications?search=PG-{token}&page=2&pageSize=5");
        Assert.Equal(HttpStatusCode.OK, page2.StatusCode);

        var json = await page2.ReadJsonAsync();
        Assert.Equal(5, json.GetProperty("data").GetArrayLength());
        Assert.Equal(12, json.GetProperty("totalItems").GetInt32());
        Assert.Equal(3, json.GetProperty("totalPages").GetInt32());
        Assert.Equal(2, json.GetProperty("page").GetInt32());
        Assert.Equal(5, json.GetProperty("pageSize").GetInt32());
        Assert.True(json.GetProperty("hasPreviousPage").GetBoolean());
        Assert.True(json.GetProperty("hasNextPage").GetBoolean());
    }

    [Fact]
    public async Task GetAll_FiltersByStatus()
    {
        var token = Guid.NewGuid().ToString("N")[..8];
        var submitted = await TestSupport.CreateApplicationAsync(_client, $"ST-{token}-1");
        var approved = await TestSupport.CreateApplicationAsync(_client, $"ST-{token}-2");

        using (var move = await _client.PutJsonAsync($"/api/applications/{approved.Id}", new UpdateApplicationRequest(approved.ApplicationNumber, approved.CustomerName, approved.ProductCode, approved.Premium, "Underwriting")))
        {
            Assert.Equal(HttpStatusCode.OK, move.StatusCode);
        }

        using (var approve = await _client.PutJsonAsync($"/api/applications/{approved.Id}", new UpdateApplicationRequest(approved.ApplicationNumber, approved.CustomerName, approved.ProductCode, approved.Premium, "Approved")))
        {
            Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
        }

        using var response = await _client.GetAsync($"/api/applications?search=ST-{token}&status=Approved");
        var json = await response.ReadJsonAsync();

        var items = json.GetProperty("data").EnumerateArray().ToArray();
        Assert.Single(items);
        Assert.Equal(approved.Id, items[0].GetProperty("id").GetGuid());
        Assert.NotEqual(submitted.Id, items[0].GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task GetAll_SortsByCreatedAtInBothDirections()
    {
        var token = Guid.NewGuid().ToString("N")[..8];
        for (var i = 1; i <= 3; i++)
        {
            await TestSupport.CreateApplicationAsync(_client, $"SO-{token}-{i}");
            await Task.Delay(15); // guarantee distinct createdAt values
        }

        using var asc = await _client.GetAsync($"/api/applications?search=SO-{token}&sort=createdAt asc");
        var ascJson = await asc.ReadJsonAsync();
        var ascDates = ascJson.GetProperty("data").EnumerateArray()
            .Select(x => x.GetProperty("createdAt").GetDateTime())
            .ToArray();

        using var desc = await _client.GetAsync($"/api/applications?search=SO-{token}&sort=createdAt desc");
        var descJson = await desc.ReadJsonAsync();
        var descDates = descJson.GetProperty("data").EnumerateArray()
            .Select(x => x.GetProperty("createdAt").GetDateTime())
            .ToArray();

        Assert.Equal(ascDates.OrderBy(x => x), ascDates);
        Assert.Equal(descDates.OrderByDescending(x => x), descDates);
    }

    [Fact]
    public async Task GetAll_DefaultSort_IsCreatedAtDescending()
    {
        var token = Guid.NewGuid().ToString("N")[..8];
        for (var i = 1; i <= 3; i++)
        {
            await TestSupport.CreateApplicationAsync(_client, $"DF-{token}-{i}");
            await Task.Delay(15);
        }

        using var response = await _client.GetAsync($"/api/applications?search=DF-{token}");
        var json = await response.ReadJsonAsync();
        var dates = json.GetProperty("data").EnumerateArray()
            .Select(x => x.GetProperty("createdAt").GetDateTime())
            .ToArray();

        Assert.Equal(dates.OrderByDescending(x => x), dates);
    }

    [Theory]
    [InlineData("page=0", "page")]
    [InlineData("page=-1", "page")]
    [InlineData("page=abc", "page")]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("pageSize=101", "pageSize")]
    [InlineData("pageSize=abc", "pageSize")]
    [InlineData("status=Cancelled", "status")]
    [InlineData("sort=name asc", "sort")]
    public async Task GetAll_InvalidQueryParameters_Return400WithErrors(string query, string field)
    {
        using var response = await _client.GetAsync($"/api/applications?{query}");
        await TestSupport.AssertValidationProblemAsync(response, field);
    }

    [Fact]
    public async Task GetAll_AcceptsPageSizeBoundaries()
    {
        foreach (var pageSize in new[] { 1, 100 })
        {
            using var response = await _client.GetAsync($"/api/applications?pageSize={pageSize}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var json = await response.ReadJsonAsync();
            Assert.Equal(pageSize, json.GetProperty("pageSize").GetInt32());
        }
    }

    // ------------------------------------------------------------------
    // 7. GET /api/applications/{id}
    // ------------------------------------------------------------------

    [Fact]
    public async Task GetById_ReturnsTheApplication()
    {
        var created = await TestSupport.CreateApplicationAsync(_client);

        using var response = await _client.GetAsync($"/api/applications/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var fetched = await response.ReadAsync<ApplicationResponse>();
        Assert.Equal(created.Id, fetched.Id);
        Assert.Equal(created.ApplicationNumber, fetched.ApplicationNumber);
        Assert.Equal("Submitted", fetched.Status);
    }

    [Fact]
    public async Task GetById_UnknownId_Returns404()
    {
        using var response = await _client.GetAsync($"/api/applications/{Guid.NewGuid()}");
        var problem = await TestSupport.AssertProblemAsync(response, StatusCodes.Status404NotFound);
        Assert.Equal("Resource not found.", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task GetById_NonGuidId_Returns404()
    {
        using var response = await _client.GetAsync("/api/applications/not-a-guid");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ------------------------------------------------------------------
    // 8. PUT /api/applications/{id}
    // ------------------------------------------------------------------

    [Fact]
    public async Task Update_ChangesTheEditableFields()
    {
        var created = await TestSupport.CreateApplicationAsync(_client);

        using var response = await _client.PutJsonAsync($"/api/applications/{created.Id}", new UpdateApplicationRequest(created.ApplicationNumber, "Siti Rahma", "HEALTH-02", 4321.10m, null));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var updated = await response.ReadAsync<ApplicationResponse>();
        Assert.Equal("Siti Rahma", updated.CustomerName);
        Assert.Equal("HEALTH-02", updated.ProductCode);
        Assert.Equal(4321.10m, updated.Premium);
        Assert.Equal("Submitted", updated.Status); // unchanged when status is omitted
    }

    [Fact]
    public async Task Update_UnknownId_Returns404()
    {
        using var response = await _client.PutJsonAsync($"/api/applications/{Guid.NewGuid()}", new UpdateApplicationRequest(ApiFactory.NewApplicationNumber(), "Budi", "LIFE-01", 100m, null));

        await TestSupport.AssertProblemAsync(response, StatusCodes.Status404NotFound);
    }

    [Fact]
    public async Task Update_ToAnApplicationNumberOwnedByAnotherRecord_Returns409()
    {
        var first = await TestSupport.CreateApplicationAsync(_client);
        var second = await TestSupport.CreateApplicationAsync(_client);

        using var response = await _client.PutJsonAsync($"/api/applications/{second.Id}", new UpdateApplicationRequest(first.ApplicationNumber, second.CustomerName, second.ProductCode, second.Premium, null));

        await TestSupport.AssertProblemAsync(response, StatusCodes.Status409Conflict);
    }

    [Fact]
    public async Task Update_KeepingItsOwnNumber_IsAllowed()
    {
        var created = await TestSupport.CreateApplicationAsync(_client);

        using var response = await _client.PutJsonAsync($"/api/applications/{created.Id}", new UpdateApplicationRequest(created.ApplicationNumber, "Renamed Customer", created.ProductCode, created.Premium, null));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("Underwriting")]
    [InlineData("underwriting")]
    [InlineData("Rejected")]
    public async Task Update_AllowsValidTransitionsFromSubmitted(string target)
    {
        var created = await TestSupport.CreateApplicationAsync(_client);

        using var response = await _client.PutJsonAsync($"/api/applications/{created.Id}", new UpdateApplicationRequest(created.ApplicationNumber, created.CustomerName, created.ProductCode, created.Premium, target));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.ReadAsync<ApplicationResponse>();
        Assert.Equal(target, updated.Status, ignoreCase: true);
    }

    [Theory]
    [InlineData("Approved")] // Submitted -> Approved skips Underwriting
    [InlineData("Cancelled")] // not a documented status
    [InlineData("2")]         // numeric values are not part of the contract
    public async Task Update_RejectsInvalidOrUnknownStatus(string target)
    {
        var created = await TestSupport.CreateApplicationAsync(_client);

        using var response = await _client.PutJsonAsync($"/api/applications/{created.Id}", new UpdateApplicationRequest(created.ApplicationNumber, created.CustomerName, created.ProductCode, created.Premium, target));

        await TestSupport.AssertProblemAsync(response, StatusCodes.Status400BadRequest);

        // The record must be untouched.
        using var check = await _client.GetAsync($"/api/applications/{created.Id}");
        var current = await check.ReadAsync<ApplicationResponse>();
        Assert.Equal("Submitted", current.Status);
    }

    [Fact]
    public async Task Update_TerminalStatusCannotChange()
    {
        var created = await TestSupport.CreateApplicationAsync(_client);

        foreach (var status in new[] { "Underwriting", "Approved" })
        {
            using var move = await _client.PutJsonAsync($"/api/applications/{created.Id}", new UpdateApplicationRequest(created.ApplicationNumber, created.CustomerName, created.ProductCode, created.Premium, status));
            Assert.Equal(HttpStatusCode.OK, move.StatusCode);
        }

        using var response = await _client.PutJsonAsync($"/api/applications/{created.Id}", new UpdateApplicationRequest(created.ApplicationNumber, created.CustomerName, created.ProductCode, created.Premium, "Rejected"));

        var problem = await TestSupport.AssertProblemAsync(response, StatusCodes.Status400BadRequest);
        Assert.Contains("transition", problem.GetProperty("detail").GetString()!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Update_InvalidPayload_Returns400()
    {
        var created = await TestSupport.CreateApplicationAsync(_client);

        using var response = await _client.PutJsonAsync($"/api/applications/{created.Id}", new UpdateApplicationRequest("", "", "", 0m, null));

        await TestSupport.AssertValidationProblemAsync(response, "applicationNumber");
    }

    // ------------------------------------------------------------------
    // 9. DELETE /api/applications/{id}
    // ------------------------------------------------------------------

    [Fact]
    public async Task Delete_RemovesTheApplication_AndIsNotIdempotent()
    {
        var created = await TestSupport.CreateApplicationAsync(_client);

        using var response = await _client.DeleteAsync($"/api/applications/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        using var second = await _client.DeleteAsync($"/api/applications/{created.Id}");
        await TestSupport.AssertProblemAsync(second, StatusCodes.Status404NotFound);

        using var get = await _client.GetAsync($"/api/applications/{created.Id}");
        await TestSupport.AssertProblemAsync(get, StatusCodes.Status404NotFound);
    }

    [Fact]
    public async Task Delete_UnknownId_Returns404()
    {
        using var response = await _client.DeleteAsync($"/api/applications/{Guid.NewGuid()}");
        await TestSupport.AssertProblemAsync(response, StatusCodes.Status404NotFound);
    }

    // ------------------------------------------------------------------
    // Conventions
    // ------------------------------------------------------------------

    [Fact]
    public async Task ProblemDetails_ContainsTheRfc7807Members()
    {
        using var response = await _client.GetAsync($"/api/applications/{Guid.NewGuid()}");
        var json = await response.ReadJsonAsync();

        Assert.True(json.TryGetProperty("type", out var type));
        Assert.StartsWith("https://httpstatuses.io/404", type.GetString());
        Assert.Equal(404, json.GetProperty("status").GetInt32());
        Assert.Equal("Resource not found.", json.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("detail").GetString()));
        Assert.StartsWith("/api/applications/", json.GetProperty("instance").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("traceId").GetString()));
    }

    private static async Task<Guid> ReadIdAsync(HttpResponseMessage response)
    {
        var json = await response.ReadJsonAsync();
        return json.GetProperty("id").GetGuid();
    }
}
