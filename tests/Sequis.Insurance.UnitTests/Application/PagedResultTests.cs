using Sequis.Insurance.Application.Common;

namespace Sequis.Insurance.UnitTests.Application;

public class PagedResultTests
{
    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(1, 10, 1)]
    [InlineData(10, 10, 1)]
    [InlineData(11, 10, 2)]
    [InlineData(25, 10, 3)]
    [InlineData(100, 25, 4)]
    public void Create_ComputesTotalPagesByCeiling(int totalItems, int pageSize, int expectedPages)
    {
        var result = PagedResult<string>.Create(new[] { "a" }, 1, pageSize, totalItems);

        Assert.Equal(expectedPages, result.TotalPages);
        Assert.Equal(totalItems, result.TotalItems);
        Assert.Equal(pageSize, result.PageSize);
        Assert.Equal(1, result.Page);
    }

    [Fact]
    public void Empty_HasNoDataAndNoPages()
    {
        var result = PagedResult<string>.Empty();

        Assert.Empty(result.Data);
        Assert.Equal(0, result.TotalItems);
        Assert.Equal(0, result.TotalPages);
        Assert.Equal(1, result.Page);
        Assert.Equal(10, result.PageSize);
        Assert.False(result.HasPreviousPage);
        Assert.False(result.HasNextPage);
    }

    [Fact]
    public void HasPreviousPage_IsFalseOnTheFirstPage()
    {
        var result = PagedResult<string>.Create(new[] { "a" }, 1, 10, 30);

        Assert.False(result.HasPreviousPage);
        Assert.True(result.HasNextPage);
    }

    [Fact]
    public void HasNextPage_IsFalseOnTheLastPage()
    {
        var result = PagedResult<string>.Create(new[] { "a" }, 3, 10, 30);

        Assert.True(result.HasPreviousPage);
        Assert.False(result.HasNextPage);
    }

    [Fact]
    public void HasNextPage_IsFalseWhenThePageIsBeyondTheLastPage()
    {
        var result = PagedResult<string>.Create(Array.Empty<string>(), 9, 10, 30);

        Assert.False(result.HasNextPage);
        Assert.True(result.HasPreviousPage);
    }

    [Fact]
    public void Create_WithZeroPageSize_DoesNotDivideByZero()
    {
        var result = PagedResult<string>.Create(Array.Empty<string>(), 1, 0, 5);

        Assert.Equal(0, result.TotalPages);
    }
}
