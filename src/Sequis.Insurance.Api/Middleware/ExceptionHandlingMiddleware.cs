using System.Diagnostics;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.Api.Middleware;

/// <summary>
/// Translates exceptions into RFC 7807 ProblemDetails so every error path of the API has a
/// consistent, documented shape.
/// </summary>
public class ExceptionHandlingMiddleware
{
    /// <summary>Media type mandated by RFC 7807 for problem documents.</summary>
    internal const string ProblemContentType = "application/problem+json";

    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            await HandleAsync(context, ex);
        }
    }

    private async Task HandleAsync(HttpContext context, Exception exception)
    {
        var traceId = Activity.Current?.Id ?? context.TraceIdentifier;

        int status;
        string title;
        string detail;
        IDictionary<string, string[]>? errors = null;

        switch (exception)
        {
            case ValidationException validation:
                status = StatusCodes.Status400BadRequest;
                title = "One or more validation errors occurred.";
                detail = "The request payload failed validation.";
                errors = ToErrorDictionary(validation);
                break;

            case NotFoundException notFound:
                (status, title, detail) = (StatusCodes.Status404NotFound, "Resource not found.", notFound.Message);
                break;

            case ConflictException conflict:
                (status, title, detail) = (StatusCodes.Status409Conflict, "Conflict.", conflict.Message);
                break;

            case BusinessRuleException business:
                (status, title, detail) = (StatusCodes.Status400BadRequest, "Business rule violation.", business.Message);
                break;

            case AuthenticationFailedException auth:
                (status, title, detail) = (StatusCodes.Status401Unauthorized, "Unauthorized.", auth.Message);
                break;

            case ForbiddenException forbidden:
                (status, title, detail) = (StatusCodes.Status403Forbidden, "Forbidden.", forbidden.Message);
                break;

            case PayloadTooLargeException tooLarge:
                (status, title, detail) = (StatusCodes.Status413PayloadTooLarge, "Payload too large.", tooLarge.Message);
                break;

            case UnsupportedFileTypeException unsupported:
                (status, title, detail) = (StatusCodes.Status400BadRequest, "Unsupported file.", unsupported.Message);
                break;

            case BadHttpRequestException badRequest when badRequest.StatusCode == StatusCodes.Status413PayloadTooLarge:
                (status, title, detail) = (StatusCodes.Status413PayloadTooLarge, "Payload too large.",
                    "The uploaded file exceeds the maximum allowed size.");
                break;

            case InvalidDataException:
                (status, title, detail) = (StatusCodes.Status413PayloadTooLarge, "Payload too large.",
                    "The uploaded file exceeds the maximum allowed size.");
                break;

            case DbUpdateException dbUpdate when IsUniqueViolation(dbUpdate):
                (status, title, detail) = (StatusCodes.Status409Conflict, "Conflict.",
                    "A record with the same unique value already exists.");
                break;

            default:
                status = StatusCodes.Status500InternalServerError;
                title = "An unexpected error occurred.";
                detail = _environment.IsDevelopment()
                    ? exception.ToString()
                    : "The server encountered an unexpected condition.";
                break;
        }

        if (status >= 500)
        {
            _logger.LogError(exception, "Unhandled exception for {Method} {Path} (traceId {TraceId})",
                context.Request.Method, context.Request.Path, traceId);
        }
        else
        {
            _logger.LogWarning("Request {Method} {Path} failed with {Status}: {Message}",
                context.Request.Method, context.Request.Path, status, detail);
        }

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = context.Request.Path,
            Type = $"https://httpstatuses.io/{status}"
        };

        // 401 responses must be byte-for-byte identical for "wrong password" and "unknown user"
        // so the API cannot be used to enumerate accounts. The correlation id therefore travels
        // in the X-Trace-Id header for those responses instead of in the body.
        if (status != StatusCodes.Status401Unauthorized)
        {
            problem.Extensions["traceId"] = traceId;
        }

        if (errors is { Count: > 0 })
        {
            problem.Extensions["errors"] = errors;
        }

        context.Response.Clear();
        context.Response.StatusCode = status;
        context.Response.Headers["X-Trace-Id"] = traceId;

        // The content type must be passed to WriteAsJsonAsync: setting Response.ContentType
        // beforehand has no effect because the JSON formatter overwrites it with
        // "application/json", which would break the RFC 7807 media type contract.
        await context.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: ProblemContentType,
            cancellationToken: CancellationToken.None);
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static IDictionary<string, string[]> ToErrorDictionary(ValidationException exception) =>
        exception.Errors
            .GroupBy(e => ToCamelCase(string.IsNullOrWhiteSpace(e.PropertyName) ? "request" : e.PropertyName))
            .ToDictionary(
                g => g.Key,
                g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

    internal static string ToCamelCase(string value)
    {
        if (string.IsNullOrEmpty(value) || char.IsLower(value[0]))
        {
            return value;
        }

        // "Premium" -> "premium", "RefreshToken" -> "refreshToken"
        return char.ToLowerInvariant(value[0]) + value[1..];
    }
}
