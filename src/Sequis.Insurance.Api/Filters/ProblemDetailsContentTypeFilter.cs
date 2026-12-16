using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Sequis.Insurance.Api.Filters;

/// <summary>
/// Guarantees that every RFC 7807 payload produced by MVC (controller helpers such as
/// <c>ValidationProblem(...)</c>, model-binding failures and anything else that returns a
/// <see cref="ProblemDetails"/> value) is served with the <c>application/problem+json</c>
/// media type.
/// <para>
/// Two things conspire to downgrade the media type to <c>application/json</c>:
/// </para>
/// <list type="number">
///   <item>
///     <description>
///     <see cref="ControllerBase.ValidationProblem(ValidationProblemDetails)"/> creates a plain
///     <see cref="ObjectResult"/> without declaring a content type, so the formatter falls back
///     to its default.
///     </description>
///   </item>
///   <item>
///     <description>
///     The <c>[Produces("application/json")]</c> attribute on the controllers is itself a result
///     filter (<see cref="ProducesAttribute"/>) that clears and repopulates
///     <see cref="ObjectResult.ContentTypes"/> with <c>application/json</c>. Because attribute
///     filters run after global filters, it would undo the correction below.
///     </description>
///   </item>
/// </list>
/// <para>
/// Implementing <see cref="IOrderedFilter"/> with a maximal <see cref="Order"/> makes this filter
/// run last, so the problem media type always wins. This keeps the error contract identical to the
/// responses written directly by <c>ExceptionHandlingMiddleware</c>.
/// </para>
/// </summary>
public sealed class ProblemDetailsContentTypeFilter : IAlwaysRunResultFilter, IOrderedFilter
{
    private const string ProblemJsonContentType = "application/problem+json";

    /// <summary>Runs after every attribute/controller/action filter, including [Produces].</summary>
    public int Order => int.MaxValue;

    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is not ObjectResult objectResult || objectResult.Value is not ProblemDetails)
        {
            return;
        }

        objectResult.ContentTypes.Clear();
        objectResult.ContentTypes.Add(ProblemJsonContentType);
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
        // Nothing to do after the result has been written.
    }
}
