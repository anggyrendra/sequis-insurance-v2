using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Application.DTOs;

namespace Sequis.Insurance.Application.Services;

public record DashboardView(DashboardSummaryResponse Summary, PagedResult<ApplicationResponse> Applications);

public interface IDashboardService
{
    Task<DashboardSummaryResponse> GetSummaryAsync(CancellationToken cancellationToken = default);

    Task<PagedResult<ApplicationResponse>> GetApplicationsAsync(ApplicationQuery query, CancellationToken cancellationToken = default);

    /// <summary>Single round-trip used by the dashboard UI (summary + first page).</summary>
    Task<DashboardView> GetDashboardAsync(ApplicationQuery query, CancellationToken cancellationToken = default);
}

public class DashboardService : IDashboardService
{
    private readonly IApplicationService _applications;

    public DashboardService(IApplicationService applications) => _applications = applications;

    public Task<DashboardSummaryResponse> GetSummaryAsync(CancellationToken cancellationToken = default) =>
        _applications.GetSummaryAsync(cancellationToken);

    public Task<PagedResult<ApplicationResponse>> GetApplicationsAsync(ApplicationQuery query, CancellationToken cancellationToken = default) =>
        _applications.GetPagedAsync(query, cancellationToken);

    public async Task<DashboardView> GetDashboardAsync(ApplicationQuery query, CancellationToken cancellationToken = default)
    {
        var summary = await _applications.GetSummaryAsync(cancellationToken);
        var applications = await _applications.GetPagedAsync(query, cancellationToken);
        return new DashboardView(summary, applications);
    }
}
