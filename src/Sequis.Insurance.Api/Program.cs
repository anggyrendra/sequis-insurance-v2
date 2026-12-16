using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Sequis.Insurance.Api.Authorization;
using Sequis.Insurance.Api.Extensions;
using Sequis.Insurance.Api.Filters;
using Sequis.Insurance.Api.Http;
using Sequis.Insurance.Api.Middleware;
using Sequis.Insurance.Application;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Infrastructure;
using Sequis.Insurance.Infrastructure.Persistence;
using Sequis.Insurance.Infrastructure.Security;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// Logging (Serilog) - structured logs to console and rolling files.
// ---------------------------------------------------------------------------
builder.Host.UseSerilog((context, services, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .Enrich.WithMachineName()
    .WriteTo.Console()
    .WriteTo.File(
        path: Path.Combine(AppContext.BaseDirectory, "logs", "api-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 14));

// ---------------------------------------------------------------------------
// Configuration validation - the API refuses to start with a weak/missing JWT key.
// ---------------------------------------------------------------------------
var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
jwtOptions.Validate();

builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));

// ---------------------------------------------------------------------------
// Layers
// ---------------------------------------------------------------------------
builder.Services.AddApplicationLayer();
builder.Services.AddInfrastructureLayer(builder.Configuration);
builder.Services.AddHttpContextAccessor();

builder.Services.AddControllers(options =>
    {
        options.Filters.Add<ValidationFilter>();
        options.Filters.Add<ProblemDetailsContentTypeFilter>();
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.Configure<FormOptions>(options =>
{
    // Hard ceiling for multipart bodies; the per-file 5 MB rule is enforced by ImageValidator.
    options.MultipartBodyLengthLimit = 10 * 1024 * 1024;
});

builder.Services.AddProblemDetails();

// The [ApiController] attribute short-circuits with a 400 when model binding fails. By default that
// response is serialised as application/json; route it through ProblemJsonResult so every problem
// document in the API advertises the RFC 7807 media type.
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var errors = context.ModelState
            .Where(entry => entry.Value is { Errors.Count: > 0 })
            .GroupBy(entry => ExceptionHandlingMiddleware.ToCamelCase(
                string.IsNullOrWhiteSpace(entry.Key) ? "request" : entry.Key))
            .ToDictionary(
                group => group.Key,
                group => group
                    .SelectMany(entry => entry.Value!.Errors)
                    .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage)
                        ? "The value is invalid."
                        : error.ErrorMessage)
                    .Distinct()
                    .ToArray());

        return ProblemJsonResult.Validation(errors, context.HttpContext);
    };
});

// ---------------------------------------------------------------------------
// Authentication & authorization
// ---------------------------------------------------------------------------
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        options.SaveToken = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateLifetime = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role
        };

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                // A refresh token must never be accepted as an access token.
                var tokenType = context.Principal?.FindFirst(TokenClaims.TokenType)?.Value;
                if (!string.Equals(tokenType, TokenClaims.AccessTokenType, StringComparison.Ordinal))
                {
                    context.Fail("The supplied token is not an access token.");
                }

                return Task.CompletedTask;
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                await WriteProblemAsync(
                    context.HttpContext,
                    StatusCodes.Status401Unauthorized,
                    "Unauthorized.",
                    "A valid access token is required. Send 'Authorization: Bearer <token>'.");
            },
            OnForbidden = async context =>
            {
                await WriteProblemAsync(
                    context.HttpContext,
                    StatusCodes.Status403Forbidden,
                    "Forbidden.",
                    "You do not have permission to access this resource.");
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AuthorizationPolicies.DashboardAccess, policy =>
        policy.Requirements.Add(new DashboardAccessRequirement()));
});
builder.Services.AddSingleton<IAuthorizationHandler, DashboardAccessHandler>();

// ---------------------------------------------------------------------------
// Rate limiting (brute-force protection on the auth endpoints)
// ---------------------------------------------------------------------------
var registerLimit = builder.Configuration.GetValue("RateLimiting:Register:PermitLimit", 5);
var registerWindow = builder.Configuration.GetValue("RateLimiting:Register:WindowSeconds", 60);
var loginLimit = builder.Configuration.GetValue("RateLimiting:Login:PermitLimit", 10);
var loginWindow = builder.Configuration.GetValue("RateLimiting:Login:WindowSeconds", 60);
var refreshLimit = builder.Configuration.GetValue("RateLimiting:Refresh:PermitLimit", 30);
var refreshWindow = builder.Configuration.GetValue("RateLimiting:Refresh:WindowSeconds", 60);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("auth-register", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        PartitionKey(httpContext), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = registerLimit,
            Window = TimeSpan.FromSeconds(registerWindow),
            QueueLimit = 0,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        }));

    options.AddPolicy("auth-login", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        PartitionKey(httpContext), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = loginLimit,
            Window = TimeSpan.FromSeconds(loginWindow),
            QueueLimit = 0,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        }));

    options.AddPolicy("auth-refresh", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        PartitionKey(httpContext), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = refreshLimit,
            Window = TimeSpan.FromSeconds(refreshWindow),
            QueueLimit = 0,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        }));

    options.OnRejected = async (context, cancellationToken) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString();
        }

        await WriteProblemAsync(
            context.HttpContext,
            StatusCodes.Status429TooManyRequests,
            "Too many requests.",
            "Too many requests were sent in a short period. Please try again later.",
            cancellationToken);
    };
});

// ---------------------------------------------------------------------------
// CORS (the dashboard is served by this same host; the policy is here for other clients)
// ---------------------------------------------------------------------------
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(options =>
{
    options.AddPolicy("Default", policy =>
    {
        if (allowedOrigins.Length == 0 || allowedOrigins.Contains("*"))
        {
            policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod().WithExposedHeaders("Location", "Retry-After");
        }
        else
        {
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().WithExposedHeaders("Location", "Retry-After");
        }
    });
});

// ---------------------------------------------------------------------------
// API documentation & health checks
// ---------------------------------------------------------------------------
builder.Services.AddApiDocumentation();

var connectionString = builder.Configuration.GetConnectionString("Default") ?? string.Empty;
builder.Services.AddHealthChecks().AddNpgSql(connectionString, name: "postgres", tags: new[] { "ready" });

var app = builder.Build();

// ---------------------------------------------------------------------------
// Pipeline
// ---------------------------------------------------------------------------
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseSerilogRequestLogging();

if (app.Configuration.GetValue("Swagger:Enabled", true))
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Sequis Insurance API v1");
        options.DocumentTitle = "Sequis Insurance API";
        options.DisplayRequestDuration();
    });
}

app.UseDefaultFiles();
app.UseStaticFiles();

app.UseCors("Default");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");
app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});

// Friendly redirect so http://localhost:8080/ lands on the dashboard.
app.MapGet("/swagger", () => Results.Redirect("/swagger/index.html"));

// ---------------------------------------------------------------------------
// Database migration + seeding (with retry so Docker start-up order is not an issue)
// ---------------------------------------------------------------------------
await InitializeDatabaseAsync(app);

app.Run();

static string PartitionKey(HttpContext context) =>
    context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

static async Task WriteProblemAsync(
    HttpContext context,
    int status,
    string title,
    string detail,
    CancellationToken cancellationToken = default)
{
    if (context.Response.HasStarted)
    {
        return;
    }

    context.Response.StatusCode = status;

    var problem = new ProblemDetails
    {
        Status = status,
        Title = title,
        Detail = detail,
        Instance = context.Request.Path,
        Type = $"https://httpstatuses.io/{status}"
    };
    problem.Extensions["traceId"] = context.TraceIdentifier;

    // The content type must be supplied to WriteAsJsonAsync: assigning Response.ContentType
    // beforehand is overwritten by the JSON formatter with "application/json".
    await context.Response.WriteAsJsonAsync(
        problem,
        options: null,
        contentType: "application/problem+json",
        cancellationToken: cancellationToken);
}

static async Task InitializeDatabaseAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILogger<Program>>();
    var initializer = services.GetRequiredService<DbInitializer>();

    const int maxAttempts = 10;
    for (var attempt = 1; attempt <= maxAttempts; attempt++)
    {
        try
        {
            await initializer.InitializeAsync();
            logger.LogInformation("Database initialized successfully");
            return;
        }
        catch (Exception ex) when (attempt < maxAttempts)
        {
            logger.LogWarning(ex, "Database initialization attempt {Attempt}/{MaxAttempts} failed; retrying in 3s",
                attempt, maxAttempts);
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Database initialization failed after {MaxAttempts} attempts", maxAttempts);
            if (app.Environment.IsProduction())
            {
                throw;
            }
        }
    }
}

/// <summary>Exposed for integration tests (WebApplicationFactory&lt;Program&gt;).</summary>
public partial class Program
{
}
