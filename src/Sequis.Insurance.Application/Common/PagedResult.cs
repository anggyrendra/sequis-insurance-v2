namespace Sequis.Insurance.Application.Common;

/// <summary>
/// Pagination envelope. Serialized as { data: [...], page, pageSize, totalItems, totalPages, ... }
/// so every list endpoint keeps the documented "data" array convention.
/// </summary>
public class PagedResult<T>
{
    public IReadOnlyList<T> Data { get; init; } = Array.Empty<T>();

    public int Page { get; init; }

    public int PageSize { get; init; }

    public int TotalItems { get; init; }

    public int TotalPages { get; init; }

    public bool HasPreviousPage => Page > 1;

    public bool HasNextPage => Page < TotalPages;

    public static PagedResult<T> Create(IReadOnlyList<T> items, int page, int pageSize, int totalItems)
    {
        var totalPages = pageSize <= 0 ? 0 : (int)Math.Ceiling(totalItems / (double)pageSize);
        return new PagedResult<T>
        {
            Data = items,
            Page = page,
            PageSize = pageSize,
            TotalItems = totalItems,
            TotalPages = totalPages
        };
    }

    public static PagedResult<T> Empty(int page = 1, int pageSize = 10) =>
        Create(Array.Empty<T>(), page, pageSize, 0);
}
