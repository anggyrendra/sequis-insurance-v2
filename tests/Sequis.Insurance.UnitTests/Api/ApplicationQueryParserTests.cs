using Microsoft.AspNetCore.Http;
using Sequis.Insurance.Api.Extensions;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Domain.Enums;

namespace Sequis.Insurance.UnitTests.Api;

/// <summary>
/// The parser is the only place where query-string values become a typed query, so the
/// documented defaults and the 400-producing rules are asserted here.
/// </summary>
public class ApplicationQueryParserTests
{
    private static IQueryCollection Query(params (string Key, string Value)[] values)
    {
        var dictionary = new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>();
        foreach (var (key, value) in values)
        {
            dictionary[key] = value;
        }

        return new QueryCollection(dictionary);
    }

    [Fact]
    public void NoParameters_UsesTheDocumentedDefaults()
    {
        var ok = ApplicationQueryParser.TryParse(Query(), out var query, out var errors);

        Assert.True(ok);
        Assert.Empty(errors);
        Assert.Equal(1, query.Page);
        Assert.Equal(10, query.PageSize);
        Assert.Null(query.Status);
        Assert.Equal(ApplicationSortOrder.CreatedAtDesc, query.Sort);
        Assert.Null(query.Search);
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("7", 7)]
    [InlineData("1000", 1000)]
    public void ValidPage_IsParsed(string raw, int expected)
    {
        var ok = ApplicationQueryParser.TryParse(Query(("page", raw)), out var query, out _);

        Assert.True(ok);
        Assert.Equal(expected, query.Page);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("1.5")]
    public void InvalidPage_ProducesAValidationError(string raw)
    {
        var ok = ApplicationQueryParser.TryParse(Query(("page", raw)), out var query, out var errors);

        Assert.False(ok);
        Assert.Contains("page", errors.Keys);
        Assert.Equal(1, query.Page);
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("25", 25)]
    [InlineData("100", 100)]
    public void ValidPageSize_IsParsed(string raw, int expected)
    {
        var ok = ApplicationQueryParser.TryParse(Query(("pageSize", raw)), out var query, out _);

        Assert.True(ok);
        Assert.Equal(expected, query.PageSize);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("101")]
    [InlineData("-5")]
    [InlineData("ten")]
    public void InvalidPageSize_ProducesAValidationError(string raw)
    {
        var ok = ApplicationQueryParser.TryParse(Query(("pageSize", raw)), out var query, out var errors);

        Assert.False(ok);
        Assert.Contains("pageSize", errors.Keys);
        Assert.Equal(10, query.PageSize);
    }

    [Fact]
    public void Items_IsAcceptedAsAnAliasOfPageSize()
    {
        var ok = ApplicationQueryParser.TryParse(Query(("items", "50")), out var query, out _);

        Assert.True(ok);
        Assert.Equal(50, query.PageSize);
    }

    [Theory]
    [InlineData("Submitted", ApplicationStatus.Submitted)]
    [InlineData("underwriting", ApplicationStatus.Underwriting)]
    [InlineData("APPROVED", ApplicationStatus.Approved)]
    [InlineData("Rejected", ApplicationStatus.Rejected)]
    public void ValidStatus_IsParsedCaseInsensitively(string raw, ApplicationStatus expected)
    {
        var ok = ApplicationQueryParser.TryParse(Query(("status", raw)), out var query, out _);

        Assert.True(ok);
        Assert.Equal(expected, query.Status);
    }

    [Theory]
    [InlineData("Cancelled")]
    [InlineData("2")]
    [InlineData("Submited")]
    public void InvalidStatus_ProducesAValidationError(string raw)
    {
        var ok = ApplicationQueryParser.TryParse(Query(("status", raw)), out var query, out var errors);

        Assert.False(ok);
        Assert.Contains("status", errors.Keys);
        Assert.Null(query.Status);
    }

    [Theory]
    [InlineData("createdAt asc", ApplicationSortOrder.CreatedAtAsc)]
    [InlineData("createdAt desc", ApplicationSortOrder.CreatedAtDesc)]
    [InlineData("createdAt_asc", ApplicationSortOrder.CreatedAtAsc)]
    [InlineData("createdAtasc", ApplicationSortOrder.CreatedAtAsc)]
    [InlineData("CREATEDATDESC", ApplicationSortOrder.CreatedAtDesc)]
    public void ValidSort_IsParsed(string raw, ApplicationSortOrder expected)
    {
        var ok = ApplicationQueryParser.TryParse(Query(("sort", raw)), out var query, out _);

        Assert.True(ok);
        Assert.Equal(expected, query.Sort);
    }

    [Theory]
    [InlineData("createdAt")]
    [InlineData("premium desc")]
    [InlineData("asc")]
    public void InvalidSort_ProducesAValidationError(string raw)
    {
        var ok = ApplicationQueryParser.TryParse(Query(("sort", raw)), out _, out var errors);

        Assert.False(ok);
        Assert.Contains("sort", errors.Keys);
    }

    [Fact]
    public void Search_IsTrimmed()
    {
        var ok = ApplicationQueryParser.TryParse(Query(("search", "  budi  ")), out var query, out _);

        Assert.True(ok);
        Assert.Equal("budi", query.Search);
    }

    [Fact]
    public void SearchLongerThanOneHundredCharacters_ProducesAValidationError()
    {
        var ok = ApplicationQueryParser.TryParse(Query(("search", new string('a', 101))), out _, out var errors);

        Assert.False(ok);
        Assert.Contains("search", errors.Keys);
    }

    [Fact]
    public void QueryKeys_AreCaseInsensitive()
    {
        var ok = ApplicationQueryParser.TryParse(
            Query(("PAGE", "3"), ("PageSize", "20"), ("STATUS", "approved"), ("SORT", "createdAt asc")),
            out var query,
            out _);

        Assert.True(ok);
        Assert.Equal(3, query.Page);
        Assert.Equal(20, query.PageSize);
        Assert.Equal(ApplicationStatus.Approved, query.Status);
        Assert.Equal(ApplicationSortOrder.CreatedAtAsc, query.Sort);
    }

    [Fact]
    public void MultipleInvalidParameters_AreAllReported()
    {
        var ok = ApplicationQueryParser.TryParse(
            Query(("page", "0"), ("pageSize", "500"), ("status", "nope"), ("sort", "nope")),
            out _,
            out var errors);

        Assert.False(ok);
        Assert.Equal(4, errors.Count);
    }

    [Fact]
    public void BlankValues_AreTreatedAsNotProvided()
    {
        var ok = ApplicationQueryParser.TryParse(
            Query(("page", ""), ("pageSize", "  "), ("status", ""), ("sort", "")),
            out var query,
            out var errors);

        Assert.True(ok);
        Assert.Empty(errors);
        Assert.Equal(1, query.Page);
        Assert.Equal(10, query.PageSize);
        Assert.Null(query.Status);
        Assert.Equal(ApplicationSortOrder.CreatedAtDesc, query.Sort);
    }
}
