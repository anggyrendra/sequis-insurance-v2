using Microsoft.Extensions.Logging.Abstractions;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Application.DTOs;
using Sequis.Insurance.Application.Services;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Enums;
using Sequis.Insurance.Domain.Exceptions;
using Sequis.Insurance.UnitTests.Fakes;

namespace Sequis.Insurance.UnitTests.Services;

public class ApplicationServiceTests
{
    private sealed class Harness
    {
        public Harness()
        {
            Clock = new FakeClock();
            Repository = new InMemoryApplicationRepository();
            UnitOfWork = new RecordingUnitOfWork();
            Service = new ApplicationService(
                Repository,
                UnitOfWork,
                Clock,
                NullLogger<ApplicationService>.Instance);
        }

        public FakeClock Clock { get; }

        public InMemoryApplicationRepository Repository { get; }

        public RecordingUnitOfWork UnitOfWork { get; }

        public ApplicationService Service { get; }

        public InsuranceApplication Seed(
            string number = "APP-0001",
            ApplicationStatus status = ApplicationStatus.Submitted,
            string customer = "Budi Santoso",
            string product = "LIFE-01",
            decimal premium = 1250.00m,
            DateTime? createdAt = null)
        {
            var application = InsuranceApplication.Create(number, customer, product, premium, createdAt ?? Clock.UtcNow);
            if (status != ApplicationStatus.Submitted)
            {
                // Walk the state machine so seeded data is always reachable legally.
                if (status is ApplicationStatus.Approved)
                {
                    application.ChangeStatus(ApplicationStatus.Underwriting, Clock.UtcNow);
                }

                application.ChangeStatus(status, Clock.UtcNow);
            }

            Repository.Applications.Add(application);
            return application;
        }
    }

    // ------------------------------------------------------------------ create

    [Fact]
    public async Task CreateAsync_PersistsASubmittedApplication()
    {
        var harness = new Harness();

        var response = await harness.Service.CreateAsync(
            new CreateApplicationRequest("APP-1000", "Siti Nurhaliza", "HEALTH-02", 2750.50m));

        Assert.Equal("APP-1000", response.ApplicationNumber);
        Assert.Equal("Siti Nurhaliza", response.CustomerName);
        Assert.Equal("HEALTH-02", response.ProductCode);
        Assert.Equal(2750.50m, response.Premium);
        Assert.Equal(nameof(ApplicationStatus.Submitted), response.Status);
        Assert.Equal(harness.Clock.UtcNow, response.CreatedAt);
        Assert.Null(response.UpdatedAt);
        Assert.Single(harness.Repository.Applications);
        Assert.Equal(1, harness.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task CreateAsync_IgnoresAClientSuppliedStatus()
    {
        // CreateApplicationRequest has no status field at all: the aggregate always starts
        // in Submitted, which is asserted here through the returned representation.
        var harness = new Harness();

        var response = await harness.Service.CreateAsync(
            new CreateApplicationRequest("APP-1001", "Andi", "LIFE-01", 100m));

        Assert.Equal("Submitted", response.Status);
    }

    [Theory]
    [InlineData("APP-0001")]
    [InlineData("app-0001")]
    public async Task CreateAsync_WithDuplicateNumber_ThrowsConflict(string number)
    {
        var harness = new Harness();
        harness.Seed("APP-0001");

        var exception = await Assert.ThrowsAsync<ConflictException>(
            () => harness.Service.CreateAsync(new CreateApplicationRequest(number, "Andi", "LIFE-01", 100m)));

        Assert.Contains("already exists", exception.Message);
        Assert.Single(harness.Repository.Applications);
        Assert.Equal(0, harness.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task CreateAsync_RoundsThePremiumToTwoDecimals()
    {
        var harness = new Harness();

        var response = await harness.Service.CreateAsync(
            new CreateApplicationRequest("APP-1002", "Andi", "LIFE-01", 99.999m));

        Assert.Equal(100.00m, response.Premium);
    }

    [Fact]
    public async Task CreateAsync_TrimsTheApplicationNumber()
    {
        var harness = new Harness();

        var response = await harness.Service.CreateAsync(
            new CreateApplicationRequest("  APP-1003  ", "Andi", "LIFE-01", 100m));

        Assert.Equal("APP-1003", response.ApplicationNumber);
    }

    // -------------------------------------------------------------------- read

    [Fact]
    public async Task GetByIdAsync_ReturnsTheApplication()
    {
        var harness = new Harness();
        var seeded = harness.Seed();

        var response = await harness.Service.GetByIdAsync(seeded.Id);

        Assert.Equal(seeded.Id, response.Id);
        Assert.Equal("APP-0001", response.ApplicationNumber);
    }

    [Fact]
    public async Task GetByIdAsync_WithUnknownId_ThrowsNotFound()
    {
        var harness = new Harness();
        var id = Guid.NewGuid();

        var exception = await Assert.ThrowsAsync<NotFoundException>(
            () => harness.Service.GetByIdAsync(id));

        Assert.Contains(id.ToString(), exception.Message);
    }

    [Fact]
    public async Task GetPagedAsync_ReturnsTheDocumentedEnvelope()
    {
        var harness = new Harness();
        for (var i = 1; i <= 12; i++)
        {
            harness.Seed($"APP-{i:0000}", createdAt: harness.Clock.UtcNow.AddMinutes(i));
        }

        var page = await harness.Service.GetPagedAsync(new ApplicationQuery { Page = 2, PageSize = 5 });

        Assert.Equal(5, page.Data.Count);
        Assert.Equal(2, page.Page);
        Assert.Equal(5, page.PageSize);
        Assert.Equal(12, page.TotalItems);
        Assert.Equal(3, page.TotalPages);
        Assert.True(page.HasPreviousPage);
        Assert.True(page.HasNextPage);
    }

    [Fact]
    public async Task GetPagedAsync_SortsByCreatedAtDescendingByDefault()
    {
        var harness = new Harness();
        harness.Seed("APP-0001", createdAt: harness.Clock.UtcNow.AddMinutes(1));
        harness.Seed("APP-0002", createdAt: harness.Clock.UtcNow.AddMinutes(2));
        harness.Seed("APP-0003", createdAt: harness.Clock.UtcNow.AddMinutes(3));

        var page = await harness.Service.GetPagedAsync(new ApplicationQuery());

        Assert.Equal(new[] { "APP-0003", "APP-0002", "APP-0001" }, page.Data.Select(x => x.ApplicationNumber));
    }

    [Fact]
    public async Task GetPagedAsync_SortsByCreatedAtAscendingWhenRequested()
    {
        var harness = new Harness();
        harness.Seed("APP-0001", createdAt: harness.Clock.UtcNow.AddMinutes(1));
        harness.Seed("APP-0002", createdAt: harness.Clock.UtcNow.AddMinutes(2));
        harness.Seed("APP-0003", createdAt: harness.Clock.UtcNow.AddMinutes(3));

        var page = await harness.Service.GetPagedAsync(
            new ApplicationQuery { Sort = ApplicationSortOrder.CreatedAtAsc });

        Assert.Equal(new[] { "APP-0001", "APP-0002", "APP-0003" }, page.Data.Select(x => x.ApplicationNumber));
    }

    [Fact]
    public async Task GetPagedAsync_FiltersByStatus()
    {
        var harness = new Harness();
        harness.Seed("APP-0001", ApplicationStatus.Submitted);
        harness.Seed("APP-0002", ApplicationStatus.Underwriting);
        harness.Seed("APP-0003", ApplicationStatus.Approved);
        harness.Seed("APP-0004", ApplicationStatus.Rejected);

        var page = await harness.Service.GetPagedAsync(
            new ApplicationQuery { Status = ApplicationStatus.Approved });

        var item = Assert.Single(page.Data);
        Assert.Equal("APP-0003", item.ApplicationNumber);
        Assert.Equal(1, page.TotalItems);
    }

    [Fact]
    public async Task GetPagedAsync_WithNoMatches_ReturnsAnEmptyDataArray()
    {
        var harness = new Harness();

        var page = await harness.Service.GetPagedAsync(new ApplicationQuery());

        Assert.Empty(page.Data);
        Assert.Equal(0, page.TotalItems);
        Assert.Equal(0, page.TotalPages);
    }

    // ------------------------------------------------------------------ update

    [Fact]
    public async Task UpdateAsync_ChangesTheEditableFields()
    {
        var harness = new Harness();
        var seeded = harness.Seed();

        var response = await harness.Service.UpdateAsync(
            seeded.Id,
            new UpdateApplicationRequest("APP-0001", "Budi Updated", "LIFE-02", 5000.00m, null));

        Assert.Equal("Budi Updated", response.CustomerName);
        Assert.Equal("LIFE-02", response.ProductCode);
        Assert.Equal(5000.00m, response.Premium);
        Assert.Equal("Submitted", response.Status);
        Assert.NotNull(response.UpdatedAt);
    }

    [Fact]
    public async Task UpdateAsync_WithUnknownId_ThrowsNotFound()
    {
        var harness = new Harness();

        await Assert.ThrowsAsync<NotFoundException>(() => harness.Service.UpdateAsync(
            Guid.NewGuid(),
            new UpdateApplicationRequest("APP-0001", "Budi", "LIFE-01", 100m, null)));
    }

    [Fact]
    public async Task UpdateAsync_WithDuplicateNumber_ThrowsConflict()
    {
        var harness = new Harness();
        harness.Seed("APP-0001");
        var second = harness.Seed("APP-0002");

        var exception = await Assert.ThrowsAsync<ConflictException>(() => harness.Service.UpdateAsync(
            second.Id,
            new UpdateApplicationRequest("APP-0001", "Budi", "LIFE-01", 100m, null)));

        Assert.Contains("already exists", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_KeepingItsOwnNumber_IsAllowed()
    {
        var harness = new Harness();
        var seeded = harness.Seed("APP-0001");

        var response = await harness.Service.UpdateAsync(
            seeded.Id,
            new UpdateApplicationRequest("APP-0001", "Budi", "LIFE-01", 100m, null));

        Assert.Equal("APP-0001", response.ApplicationNumber);
    }

    [Fact]
    public async Task UpdateAsync_AppliesAValidStatusTransition()
    {
        var harness = new Harness();
        var seeded = harness.Seed();

        var response = await harness.Service.UpdateAsync(
            seeded.Id,
            new UpdateApplicationRequest("APP-0001", "Budi", "LIFE-01", 1250m, "Underwriting"));

        Assert.Equal("Underwriting", response.Status);
        Assert.Equal(ApplicationStatus.Underwriting, seeded.Status);
    }

    [Fact]
    public async Task UpdateAsync_AcceptsTheStatusCaseInsensitively()
    {
        var harness = new Harness();
        var seeded = harness.Seed();

        var response = await harness.Service.UpdateAsync(
            seeded.Id,
            new UpdateApplicationRequest("APP-0001", "Budi", "LIFE-01", 1250m, "underwriting"));

        Assert.Equal("Underwriting", response.Status);
    }

    [Fact]
    public async Task UpdateAsync_WithInvalidTransition_ThrowsBusinessRule()
    {
        var harness = new Harness();
        var seeded = harness.Seed();

        await Assert.ThrowsAsync<BusinessRuleException>(() => harness.Service.UpdateAsync(
            seeded.Id,
            new UpdateApplicationRequest("APP-0001", "Budi", "LIFE-01", 1250m, "Approved")));

        Assert.Equal(ApplicationStatus.Submitted, seeded.Status);
    }

    [Fact]
    public async Task UpdateAsync_WithUnknownStatus_ThrowsBusinessRule()
    {
        var harness = new Harness();
        var seeded = harness.Seed();

        var exception = await Assert.ThrowsAsync<BusinessRuleException>(() => harness.Service.UpdateAsync(
            seeded.Id,
            new UpdateApplicationRequest("APP-0001", "Budi", "LIFE-01", 1250m, "Cancelled")));

        Assert.Contains("Unknown status", exception.Message);
        Assert.Contains("Submitted", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_WithNullStatus_KeepsTheCurrentStatus()
    {
        var harness = new Harness();
        var seeded = harness.Seed(status: ApplicationStatus.Underwriting);

        var response = await harness.Service.UpdateAsync(
            seeded.Id,
            new UpdateApplicationRequest("APP-0001", "Budi", "LIFE-01", 1250m, null));

        Assert.Equal("Underwriting", response.Status);
    }

    // ------------------------------------------------------------------ delete

    [Fact]
    public async Task DeleteAsync_RemovesTheApplication()
    {
        var harness = new Harness();
        var seeded = harness.Seed();

        await harness.Service.DeleteAsync(seeded.Id);

        Assert.Empty(harness.Repository.Applications);
        Assert.Equal(1, harness.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task DeleteAsync_WithUnknownId_ThrowsNotFound()
    {
        var harness = new Harness();

        await Assert.ThrowsAsync<NotFoundException>(() => harness.Service.DeleteAsync(Guid.NewGuid()));
    }

    // ----------------------------------------------------------------- summary

    [Fact]
    public async Task GetSummaryAsync_CountsEveryStatus()
    {
        var harness = new Harness();
        harness.Seed("APP-0001", ApplicationStatus.Submitted);
        harness.Seed("APP-0002", ApplicationStatus.Submitted);
        harness.Seed("APP-0003", ApplicationStatus.Underwriting);
        harness.Seed("APP-0004", ApplicationStatus.Approved);
        harness.Seed("APP-0005", ApplicationStatus.Rejected);

        var summary = await harness.Service.GetSummaryAsync();

        Assert.Equal(5, summary.TotalApplications);
        Assert.Equal(2, summary.Submitted);
        Assert.Equal(1, summary.Underwriting);
        Assert.Equal(1, summary.Approved);
        Assert.Equal(1, summary.Rejected);
    }

    [Fact]
    public async Task GetSummaryAsync_WithNoData_ReturnsZeroes()
    {
        var harness = new Harness();

        var summary = await harness.Service.GetSummaryAsync();

        Assert.Equal(0, summary.TotalApplications);
        Assert.Equal(0, summary.Submitted + summary.Underwriting + summary.Approved + summary.Rejected);
    }
}
