using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sequis.Insurance.Api.Extensions;
using Sequis.Insurance.Api.Http;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Application.DTOs;
using Sequis.Insurance.Application.Services;

namespace Sequis.Insurance.Api.Controllers;

/// <summary>
/// CRUD endpoints for insurance applications. All endpoints require a valid access token.
/// </summary>
[ApiController]
[Route("api/applications")]
[Authorize]
[Produces("application/json")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
public class ApplicationsController : ControllerBase
{
    private readonly IApplicationService _applications;

    public ApplicationsController(IApplicationService applications) => _applications = applications;

    /// <summary>Creates a new insurance application. The initial status is always "Submitted".</summary>
    /// <response code="201">The application was created.</response>
    /// <response code="400">Validation failed (missing fields, premium &lt;= 0, ...).</response>
    /// <response code="409">The application number already exists.</response>
    [HttpPost]
    [ProducesResponseType(typeof(ApplicationResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateApplicationRequest request, CancellationToken cancellationToken)
    {
        var created = await _applications.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Returns a paginated, filterable and sortable list of applications.</summary>
    /// <param name="page">Page number, starting at 1 (default 1).</param>
    /// <param name="pageSize">Items per page, 1-100 (default 10).</param>
    /// <param name="status">Optional status filter: Submitted, Underwriting, Approved or Rejected.</param>
    /// <param name="sort">Sort order: "createdAt asc" or "createdAt desc" (default "createdAt desc").</param>
    /// <param name="search">Optional free-text search on application number, customer name or product code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <response code="200">A paged collection wrapped in a "data" array.</response>
    /// <response code="400">Invalid query parameters.</response>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<ApplicationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetAll(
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

        var result = await _applications.GetPagedAsync(query, cancellationToken);
        return Ok(result);
    }

    /// <summary>Returns a single application by its identifier.</summary>
    /// <response code="200">The application was found.</response>
    /// <response code="404">No application exists with the supplied id.</response>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApplicationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApplicationResponse>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var application = await _applications.GetByIdAsync(id, cancellationToken);
        return Ok(application);
    }

    /// <summary>Updates an existing application. The optional status must follow the allowed transitions.</summary>
    /// <response code="200">The application was updated.</response>
    /// <response code="400">Validation failed or the status transition is not allowed.</response>
    /// <response code="404">No application exists with the supplied id.</response>
    /// <response code="409">The new application number is already used by another application.</response>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(ApplicationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApplicationResponse>> Update(
        Guid id,
        [FromBody] UpdateApplicationRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await _applications.UpdateAsync(id, request, cancellationToken);
        return Ok(updated);
    }

    /// <summary>Deletes an application together with its images.</summary>
    /// <response code="204">The application was deleted.</response>
    /// <response code="404">No application exists with the supplied id.</response>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await _applications.DeleteAsync(id, cancellationToken);
        return NoContent();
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
