using Sequis.Insurance.Domain.Enums;

namespace Sequis.Insurance.Application.Common;

public enum ApplicationSortOrder
{
    CreatedAtAsc,
    CreatedAtDesc
}

/// <summary>
/// Normalized query object used by the application service. Values are already clamped to
/// the documented ranges (page >= 1, 1 &lt;= pageSize &lt;= 100) by the API layer.
/// </summary>
public sealed record ApplicationQuery
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 10;
    public const int MaxPageSize = 100;

    public int Page { get; init; } = DefaultPage;

    public int PageSize { get; init; } = DefaultPageSize;

    public ApplicationStatus? Status { get; init; }

    public ApplicationSortOrder Sort { get; init; } = ApplicationSortOrder.CreatedAtDesc;

    /// <summary>Optional free-text search on application number / customer name / product code.</summary>
    public string? Search { get; init; }
}
