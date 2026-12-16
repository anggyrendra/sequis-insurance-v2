using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Domain.Entities;

namespace Sequis.Insurance.Application.Interfaces;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Case-insensitive lookup by username.</summary>
    Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(string username, CancellationToken cancellationToken = default);

    Task AddAsync(User user, CancellationToken cancellationToken = default);
}

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    Task AddAsync(RefreshToken token, CancellationToken cancellationToken = default);

    /// <summary>Revokes every active refresh token of a user (used on token reuse detection).</summary>
    Task RevokeAllForUserAsync(Guid userId, DateTime utcNow, string reason, CancellationToken cancellationToken = default);

    Task<int> DeleteExpiredAsync(DateTime utcNow, CancellationToken cancellationToken = default);
}

public interface IInsuranceApplicationRepository
{
    Task<InsuranceApplication?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<InsuranceApplication?> GetByNumberAsync(string applicationNumber, CancellationToken cancellationToken = default);

    Task<bool> ExistsByNumberAsync(string applicationNumber, Guid? excludeId = null, CancellationToken cancellationToken = default);

    Task AddAsync(InsuranceApplication application, CancellationToken cancellationToken = default);

    void Remove(InsuranceApplication application);

    Task<PagedResult<InsuranceApplication>> GetPagedAsync(ApplicationQuery query, CancellationToken cancellationToken = default);

    Task<DashboardSummaryResponseCounts> GetSummaryAsync(CancellationToken cancellationToken = default);
}

/// <summary>Image metadata without the binary payload.</summary>
public record ImageMetadata(
    Guid Id,
    Guid ApplicationId,
    string FileName,
    string ContentType,
    long FileSize,
    DateTime CreatedAt);

public interface IApplicationImageRepository
{
    Task<ApplicationImage?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ImageMetadata>> GetMetadataByApplicationIdAsync(Guid applicationId, CancellationToken cancellationToken = default);

    Task<int> CountByApplicationIdAsync(Guid applicationId, CancellationToken cancellationToken = default);

    Task AddAsync(ApplicationImage image, CancellationToken cancellationToken = default);

    void Remove(ApplicationImage image);
}

/// <summary>Lightweight projection used by the dashboard summary.</summary>
public record DashboardSummaryResponseCounts(int Total, int Submitted, int Underwriting, int Approved, int Rejected);

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
