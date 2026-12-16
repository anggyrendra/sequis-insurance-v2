using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Sequis.Insurance.Application.DTOs;

namespace Sequis.Insurance.IntegrationTests;

/// <summary>
/// Boots the real API (full middleware pipeline, real PostgreSQL, real JWT signing) against a
/// throw-away database so every test class gets a pristine schema. The database is created by
/// EF Core migrations on start-up and dropped when the factory is disposed.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    /// <summary>Signing key used by the test host (must satisfy the 32 character minimum).</summary>
    public const string SigningKey = "integration-test-signing-key-0123456789abcdef";

    public const string AdminUsername = "admin";
    public const string AdminPassword = "Admin123!";

    private readonly string _databaseName;
    private bool _databaseDropped;
    private string? _cachedAdminToken;

    public ApiFactory()
    {
        // PostgreSQL identifiers are limited to 63 characters; 30 keeps it comfortably short.
        _databaseName = ("sequis_it_" + Guid.NewGuid().ToString("N"))[..30];
    }

    public string DatabaseName => _databaseName;

    public string ConnectionString =>
        $"Host=localhost;Port=5432;Database={_databaseName};Username=postgres;Password=postgres";

    /// <summary>
    /// Configuration pushed into the host. <see cref="IWebHostBuilder.UseSetting"/> is used
    /// because the values must be visible to <c>Program.cs</c> *before* the host is built
    /// (the JWT options are validated there and the app refuses to start with a weak key).
    /// </summary>
    protected virtual IReadOnlyDictionary<string, string?> ConfigurationOverrides => new Dictionary<string, string?>
    {
        ["ConnectionStrings:Default"] = ConnectionString,
        ["Jwt:Issuer"] = "sequis-insurance-api",
        ["Jwt:Audience"] = "sequis-insurance-client",
        ["Jwt:SigningKey"] = SigningKey,
        ["Jwt:AccessTokenMinutes"] = "15",
        ["Jwt:RefreshTokenDays"] = "7",
        ["Database:MigrateOnStartup"] = "true",
        ["Database:EnsureDatabaseCreated"] = "true",
        ["Seeding:Enabled"] = "true",
        ["Seeding:AdminUsername"] = AdminUsername,
        ["Seeding:AdminPassword"] = AdminPassword,
        ["Seeding:DemoData"] = "false",
        // Tests must never trip the brute-force limiter; the limiter has its own test class.
        ["RateLimiting:Register:PermitLimit"] = "100000",
        ["RateLimiting:Login:PermitLimit"] = "100000",
        ["RateLimiting:Refresh:PermitLimit"] = "100000",
        ["Swagger:Enabled"] = "false",
        ["Serilog:MinimumLevel:Default"] = "Warning"
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        foreach (var (key, value) in ConfigurationOverrides)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(ConfigurationOverrides));
    }

    // ---------------------------------------------------------------------
    // Helpers used by the test classes
    // ---------------------------------------------------------------------

    /// <summary>Creates a client with no credentials.</summary>
    public HttpClient CreateAnonymousClient() => CreateClient();

    /// <summary>Logs in as the seeded reviewer account and returns a client with the access token attached.</summary>
    public async Task<HttpClient> CreateAdminClientAsync()
    {
        // BCrypt verification is deliberately slow; log in once per factory.
        _cachedAdminToken ??= (await LoginAsync(AdminUsername, AdminPassword)).AccessToken;
        return CreateClientWithToken(_cachedAdminToken);
    }

    public HttpClient CreateClientWithToken(string accessToken)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    public async Task<TokenResponse> LoginAsync(string username, string password)
    {
        using var client = CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(username, password));

        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
    }

    /// <summary>Registers a brand new regular user and returns the issued tokens.</summary>
    public async Task<TokenResponse> RegisterAndLoginAsync(string? username = null, string password = "Secret123")
    {
        var name = username ?? NewUsername();

        using var client = CreateClient();
        using var register = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(name, password));
        register.EnsureSuccessStatusCode();

        return await LoginAsync(name, password);
    }

    /// <summary>Produces a unique, spec-compliant username so tests never collide.</summary>
    public static string NewUsername() => "user_" + Guid.NewGuid().ToString("N")[..12];

    /// <summary>Produces a unique application number so tests never collide.</summary>
    public static string NewApplicationNumber() => "APP-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            DropDatabase();
        }
    }

    private void DropDatabase()
    {
        if (_databaseDropped)
        {
            return;
        }

        _databaseDropped = true;

        try
        {
            var maintenance = new NpgsqlConnectionStringBuilder(ConnectionString) { Database = "postgres" };

            using var connection = new NpgsqlConnection(maintenance.ConnectionString);
            connection.Open();

            using (var terminate = connection.CreateCommand())
            {
                terminate.CommandText =
                    "SELECT pg_terminate_backend(pid) FROM pg_stat_activity " +
                    "WHERE datname = @name AND pid <> pg_backend_pid()";
                terminate.Parameters.AddWithValue("name", _databaseName);
                terminate.ExecuteNonQuery();
            }

            using var drop = connection.CreateCommand();
            drop.CommandText = $"DROP DATABASE IF EXISTS \"{_databaseName}\"";
            drop.ExecuteNonQuery();
        }
        catch
        {
            // Best effort only: a leftover test database must never fail a green test run.
        }
    }
}
