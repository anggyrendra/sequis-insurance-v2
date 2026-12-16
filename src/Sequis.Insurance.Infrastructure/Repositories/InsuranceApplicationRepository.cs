using Microsoft.EntityFrameworkCore;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Application.Interfaces;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Enums;
using Sequis.Insurance.Infrastructure.Persistence;

namespace Sequis.Insurance.Infrastructure.Repositories;

public class InsuranceApplicationRepository : IInsuranceApplicationRepository
{
    private readonly InsuranceDbContext _context;

    public InsuranceApplicationRepository(InsuranceDbContext context) => _context = context;

    // Tracked on purpose: the returned aggregate is mutated by the update/delete use cases.
    public Task<InsuranceApplication?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _context.Applications
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    // Application numbers are human-entered business keys, so lookups are case-insensitive:
    // "app-001" and "APP-001" are the same application as far as the API contract is concerned.
    public Task<InsuranceApplication?> GetByNumberAsync(string applicationNumber, CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(applicationNumber);

        return _context.Applications
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ApplicationNumber.ToLower() == normalized, cancellationToken);
    }

    public Task<bool> ExistsByNumberAsync(string applicationNumber, Guid? excludeId = null, CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(applicationNumber);

        return _context.Applications
            .AsNoTracking()
            .AnyAsync(
                x => x.ApplicationNumber.ToLower() == normalized && (excludeId == null || x.Id != excludeId),
                cancellationToken);
    }

    private static string Normalize(string applicationNumber) => applicationNumber.Trim().ToLowerInvariant();

    public async Task AddAsync(InsuranceApplication application, CancellationToken cancellationToken = default) =>
        await _context.Applications.AddAsync(application, cancellationToken);

    public void Remove(InsuranceApplication application) => _context.Applications.Remove(application);

    public async Task<PagedResult<InsuranceApplication>> GetPagedAsync(ApplicationQuery query, CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, ApplicationQuery.MaxPageSize);

        var source = _context.Applications.AsNoTracking().AsQueryable();

        if (query.Status.HasValue)
        {
            source = source.Where(x => x.Status == query.Status.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            var pattern = $"%{term}%";
            source = source.Where(x =>
                EF.Functions.ILike(x.ApplicationNumber, pattern) ||
                EF.Functions.ILike(x.CustomerName, pattern) ||
                EF.Functions.ILike(x.ProductCode, pattern));
        }

        // Count and page are executed as two cheap queries; the ordering is deterministic
        // (created_at plus id as tie-breaker) so pages never overlap.
        var totalItems = await source.CountAsync(cancellationToken);

        source = query.Sort == ApplicationSortOrder.CreatedAtAsc
            ? source.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
            : source.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id);

        var items = await source
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return PagedResult<InsuranceApplication>.Create(items, page, pageSize, totalItems);
    }

    public async Task<DashboardSummaryResponseCounts> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        // One grouped query instead of five COUNT queries.
        var grouped = await _context.Applications
            .AsNoTracking()
            .GroupBy(x => x.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        int CountOf(ApplicationStatus status) => grouped.FirstOrDefault(x => x.Status == status)?.Count ?? 0;

        return new DashboardSummaryResponseCounts(
            grouped.Sum(x => x.Count),
            CountOf(ApplicationStatus.Submitted),
            CountOf(ApplicationStatus.Underwriting),
            CountOf(ApplicationStatus.Approved),
            CountOf(ApplicationStatus.Rejected));
    }
}
