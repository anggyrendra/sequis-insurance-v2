using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Domain.Enums;

namespace Sequis.Insurance.Api.Extensions;

/// <summary>
/// Parses and validates the documented query string parameters:
/// page (>= 1), pageSize (1..100), status (optional), sort (createdAt asc|desc).
/// Invalid values produce a 400 with an "errors" object instead of being silently ignored.
/// </summary>
public static class ApplicationQueryParser
{
    public static bool TryParse(
        IQueryCollection queryString,
        out ApplicationQuery query,
        out Dictionary<string, string[]> errors)
    {
        errors = new Dictionary<string, string[]>();
        var page = ApplicationQuery.DefaultPage;
        var pageSize = ApplicationQuery.DefaultPageSize;
        ApplicationStatus? status = null;
        var sort = ApplicationSortOrder.CreatedAtDesc;
        string? search = null;

        if (TryGetValue(queryString, "page", out var rawPage) && !string.IsNullOrWhiteSpace(rawPage))
        {
            if (!int.TryParse(rawPage, out page) || page < 1)
            {
                errors["page"] = new[] { "page must be an integer greater than or equal to 1." };
                page = ApplicationQuery.DefaultPage;
            }
        }

        // "items" is accepted as an alias of "pageSize".
        if ((TryGetValue(queryString, "pageSize", out var rawPageSize)
             || TryGetValue(queryString, "items", out rawPageSize))
            && !string.IsNullOrWhiteSpace(rawPageSize))
        {
            if (!int.TryParse(rawPageSize, out pageSize) || pageSize < 1 || pageSize > ApplicationQuery.MaxPageSize)
            {
                errors["pageSize"] = new[] { $"pageSize must be an integer between 1 and {ApplicationQuery.MaxPageSize}." };
                pageSize = ApplicationQuery.DefaultPageSize;
            }
        }

        if (TryGetValue(queryString, "status", out var rawStatus) && !string.IsNullOrWhiteSpace(rawStatus))
        {
            if (ApplicationStatusRules.TryParseName(rawStatus, out var parsed))
            {
                status = parsed;
            }
            else
            {
                errors["status"] = new[]
                {
                    $"status must be one of: {string.Join(", ", ApplicationStatusRules.All)}."
                };
            }
        }

        if (TryGetValue(queryString, "sort", out var rawSort) && !string.IsNullOrWhiteSpace(rawSort))
        {
            var normalized = rawSort.Replace(" ", string.Empty).Replace("_", string.Empty).ToLowerInvariant();
            switch (normalized)
            {
                case "createdatasc":
                    sort = ApplicationSortOrder.CreatedAtAsc;
                    break;
                case "createdatdesc":
                    sort = ApplicationSortOrder.CreatedAtDesc;
                    break;
                default:
                    errors["sort"] = new[] { "sort must be either 'createdAt asc' or 'createdAt desc'." };
                    break;
            }
        }

        if (TryGetValue(queryString, "search", out var rawSearch) && !string.IsNullOrWhiteSpace(rawSearch))
        {
            search = rawSearch.Trim();
            if (search.Length > 100)
            {
                errors["search"] = new[] { "search must be at most 100 characters." };
            }
        }

        query = new ApplicationQuery
        {
            Page = page,
            PageSize = pageSize,
            Status = status,
            Sort = sort,
            Search = search
        };

        return errors.Count == 0;
    }

    private static bool TryGetValue(IQueryCollection queryString, string key, out string value)
    {
        // Query keys are case-insensitive in ASP.NET Core, but be explicit for clarity.
        foreach (var pair in queryString)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                value = pair.Value.ToString();
                return true;
            }
        }

        value = string.Empty;
        return false;
    }
}
