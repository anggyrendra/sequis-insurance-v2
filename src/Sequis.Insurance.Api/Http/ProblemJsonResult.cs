using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Sequis.Insurance.Api.Http;

/// <summary>
/// Writes an RFC 7807 problem document with the <c>application/problem+json</c> media type.
/// <para>
/// MVC's built-in helpers cannot be relied on for this. <c>ValidationProblem(...)</c> produces a
/// plain <see cref="ObjectResult"/> with no declared content type, and the
/// <c>[Produces("application/json")]</c> attribute on the controllers is itself a result filter
/// that repopulates the content types with <c>application/json</c> — even for results produced by
/// a global filter ordered last. Writing the response directly removes both failure modes and
/// keeps the media type identical to the responses produced by the exception middleware.
/// </para>
/// </summary>
public sealed class ProblemJsonResult : IActionResult
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly ProblemDetails _problem;

    public ProblemJsonResult(ProblemDetails problem) => _problem = problem;

    public ProblemJsonResult(ValidationProblemDetails problem) => _problem = problem;

    public static ProblemJsonResult Validation(
        IDictionary<string, string[]> errors,
        HttpContext context,
        string title = "One or more validation errors occurred.",
        string? detail = null)
    {
        var problem = new ValidationProblemDetails(errors)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = title,
            Detail = detail,
            Instance = context.Request.Path,
            Type = "https://httpstatuses.io/400"
        };

        problem.Extensions["traceId"] = context.TraceIdentifier;
        return new ProblemJsonResult(problem);
    }

    public async Task ExecuteResultAsync(ActionContext context)
    {
        var response = context.HttpContext.Response;

        response.StatusCode = _problem.Status ?? StatusCodes.Status400BadRequest;
        response.ContentType = "application/problem+json; charset=utf-8";

        // Remove any content type the framework may have negotiated for this result.
        response.Headers[HeaderNames.ContentType] = "application/problem+json; charset=utf-8";

        // Serialise using the *runtime* type. Serialising through the declared ProblemDetails type
        // would drop ValidationProblemDetails.Errors, because System.Text.Json only writes the
        // members of the type it is given.
        var payload = JsonSerializer.Serialize(_problem, _problem.GetType(), SerializerOptions);

        await response.WriteAsync(payload);
    }
}
