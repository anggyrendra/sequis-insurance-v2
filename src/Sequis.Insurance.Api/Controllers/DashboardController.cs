using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sequis.Insurance.Api.Authorization;
using Sequis.Insurance.Api.Extensions;
using Sequis.Insurance.Api.Http;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Application.DTOs;
using Sequis.Insurance.Application.Services;

namespace Sequis.Insurance.Api.Controllers;

/// <summary>
/// Read-only endpoints used by the public dashboard.
/// </summary>
/// <remarks>
/// The dashboard is publicly accessible (no login required). If a caller *does* send a valid
/// access token, the token must belong to a privileged (Admin) user; a regular authenticated
/// user receives 403 as described in the registration section of the specification.
/// </remarks>
[ApiController]
[Route("api/dashboard")]
[Authorize(Policy = AuthorizationPolicies.DashboardAccess)]
[Produces("application/json")]
public class DashboardController : ControllerBase
{
    private readonly IDashboardService _dashboard;

    public DashboardController(IDashboardService dashboard) => _dashboard = dashboard;

    /// <summary>Returns the application counters shown on the dashboard cards.</summary>
    /// <response code="200">The summary counters (all zero when there is no data).</response>
    /// <response code="403">The supplied access token belongs to a non-privileged user.</response>
    [HttpGet("summary")]
    [ProducesResponseType(typeof(DashboardSummaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<DashboardSummaryResponse>> GetSummary(CancellationToken cancellationToken)
    {
        var summary = await _dashboard.GetSummaryAsync(cancellationToken);
        return Ok(summary);
    }

    /// <summary>Returns the paginated application table used by the dashboard.</summary>
    /// <param name="page">Page number, starting at 1 (default 1).</param>
    /// <param name="pageSize">Items per page, 1-100 (default 10).</param>
    /// <param name="status">Optional status filter: Submitted, Underwriting, Approved or Rejected.</param>
    /// <param name="sort">Sort order: "createdAt asc" or "createdAt desc" (default "createdAt desc").</param>
    /// <param name="search">Optional free-text search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <response code="200">A paged collection wrapped in a "data" array.</response>
    /// <response code="400">Invalid query parameters.</response>
    [HttpGet("applications")]
    [ProducesResponseType(typeof(PagedResult<ApplicationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetApplications(
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromQuery] string? status,
        [FromQuery] string? sort,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var queryString = new QueryCollection(BuildQuery(page, pageSize, status, sort, search));

        if (!ApplicationQueryParser.TryParse(queryString, out var query, out var errors))
        {
            return ProblemJsonResult.Validation(errors, HttpContext, "Invalid query parameters.");
        }

        var result = await _dashboard.GetApplicationsAsync(query, cancellationToken);
        return Ok(result);
    }

    /// <summary>Convenience endpoint returning the summary counters and the first page in one call.</summary>
    /// <response code="200">Summary plus a paged application collection.</response>
    [HttpGet]
    [ProducesResponseType(typeof(DashboardView), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDashboard(
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromQuery] string? status,
        [FromQuery] string? sort,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var queryString = new QueryCollection(BuildQuery(page, pageSize, status, sort, search));

        if (!ApplicationQueryParser.TryParse(queryString, out var query, out var errors))
        {
            return ProblemJsonResult.Validation(errors, HttpContext, "Invalid query parameters.");
        }

        var view = await _dashboard.GetDashboardAsync(query, cancellationToken);
        return Ok(view);
    }

    private static Dictionary<string, Microsoft.Extensions.Primitives.StringValues> BuildQuery(
        int? page, int? pageSize, string? status, string? sort, string? search)
    {
        var values = new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>();
        if (page.HasValue) values["page"] = page.Value.ToString();
        if (pageSize.HasValue) values["pageSize"] = pageSize.Value.ToString();
        if (!string.IsNullOrWhiteSpace(status)) values["status"] = status;
        if (!string.IsNullOrWhiteSpace(sort)) values["sort"] = sort;
        if (!string.IsNullOrWhiteSpace(search)) values["search"] = search;
        return values;
    }
}
