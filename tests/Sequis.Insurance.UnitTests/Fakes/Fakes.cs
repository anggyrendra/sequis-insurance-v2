using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Application.Interfaces;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Enums;

namespace Sequis.Insurance.UnitTests.Fakes;

/// <summary>Controllable clock so time-dependent rules (expiry, rotation) are testable.</summary>
public sealed class FakeClock : IDateTimeProvider
{
    public FakeClock(DateTime? utcNow = null) => UtcNow = utcNow ?? new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    public DateTime UtcNow { get; set; }

    public void Advance(TimeSpan delta) => UtcNow = UtcNow.Add(delta);
}

/// <summary>
/// Deterministic stand-in for BCrypt. The "hash" is reversible on purpose so tests can assert
/// that the raw password is never persisted, and every call is counted so the timing
/// equalisation in AuthService.LoginAsync can be verified.
/// </summary>
public sealed class FakePasswordHasher : IPasswordHasher
{
    public const string Prefix = "hash::";

    public int HashCalls { get; private set; }

    public int VerifyCalls { get; private set; }

    public string Hash(string password)
    {
        HashCalls++;
        return Prefix + password;
    }

    public bool Verify(string password, string passwordHash)
    {
        VerifyCalls++;
        return passwordHash == Prefix + password;
    }
}

/// <summary>Deterministic token factory: tokens are predictable and hashes are stable.</summary>
public sealed class FakeTokenService : ITokenService
{
    private readonly IDateTimeProvider _clock;
    private int _counter;

    public FakeTokenService(IDateTimeProvider? clock = null) => _clock = clock ?? new FakeClock();

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(7);

    public (string Token, DateTime ExpiresAt) CreateAccessToken(User user) =>
        ($"access-token-{++_counter}-{user.Username}", _clock.UtcNow.Add(AccessTokenLifetime));

    public string CreateRefreshToken() => $"refresh-token-{++_counter}";

    public string HashRefreshToken(string refreshToken) => "sha256::" + refreshToken;
}

public sealed class InMemoryUserRepository : IUserRepository
{
    public List<User> Users { get; } = new();

    public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Users.FirstOrDefault(x => x.Id == id));

    public Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default) =>
        Task.FromResult(Users.FirstOrDefault(x =>
            string.Equals(x.Username, (username ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)));

    public Task<bool> ExistsAsync(string username, CancellationToken cancellationToken = default) =>
        Task.FromResult(Users.Any(x =>
            string.Equals(x.Username, (username ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)));

    public Task AddAsync(User user, CancellationToken cancellationToken = default)
    {
        Users.Add(user);
        return Task.CompletedTask;
    }
}

public sealed class InMemoryRefreshTokenRepository : IRefreshTokenRepository
{
    public List<RefreshToken> Tokens { get; } = new();

    public int RevokeAllCalls { get; private set; }

    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        Task.FromResult(Tokens.FirstOrDefault(x => x.TokenHash == tokenHash));

    public Task AddAsync(RefreshToken token, CancellationToken cancellationToken = default)
    {
        Tokens.Add(token);
        return Task.CompletedTask;
    }

    public Task RevokeAllForUserAsync(
        Guid userId,
        DateTime utcNow,
        string reason,
        CancellationToken cancellationToken = default)
    {
        RevokeAllCalls++;
        foreach (var token in Tokens.Where(x => x.UserId == userId && !x.IsRevoked))
        {
            token.Revoke(utcNow, reason);
        }

        return Task.CompletedTask;
    }

    public Task<int> DeleteExpiredAsync(DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var removed = Tokens.RemoveAll(x => x.IsExpired(utcNow));
        return Task.FromResult(removed);
    }
}

public sealed class RecordingUnitOfWork : IUnitOfWork
{
    public int SaveCount { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveCount++;
        return Task.FromResult(1);
    }
}

public sealed class InMemoryApplicationRepository : IInsuranceApplicationRepository
{
    public List<InsuranceApplication> Applications { get; } = new();

    public Task<InsuranceApplication?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Applications.FirstOrDefault(x => x.Id == id));

    public Task<InsuranceApplication?> GetByNumberAsync(string applicationNumber, CancellationToken cancellationToken = default) =>
        Task.FromResult(Applications.FirstOrDefault(x =>
            string.Equals(x.ApplicationNumber, applicationNumber, StringComparison.OrdinalIgnoreCase)));

    public Task<bool> ExistsByNumberAsync(
        string applicationNumber,
        Guid? excludeId = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Applications.Any(x =>
            x.Id != excludeId
            && string.Equals(x.ApplicationNumber, applicationNumber, StringComparison.OrdinalIgnoreCase)));

    public Task AddAsync(InsuranceApplication application, CancellationToken cancellationToken = default)
    {
        Applications.Add(application);
        return Task.CompletedTask;
    }

    public void Remove(InsuranceApplication application) => Applications.Remove(application);

    public Task<PagedResult<InsuranceApplication>> GetPagedAsync(
        ApplicationQuery query,
        CancellationToken cancellationToken = default)
    {
        IEnumerable<InsuranceApplication> items = Applications;

        if (query.Status.HasValue)
        {
            items = items.Where(x => x.Status == query.Status.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            items = items.Where(x =>
                x.ApplicationNumber.Contains(term, StringComparison.OrdinalIgnoreCase)
                || x.CustomerName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || x.ProductCode.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        items = query.Sort == ApplicationSortOrder.CreatedAtAsc
            ? items.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
            : items.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id);

        var total = items.Count();
        var page = items
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToList();

        return Task.FromResult(PagedResult<InsuranceApplication>.Create(page, query.Page, query.PageSize, total));
    }

    public Task<DashboardSummaryResponseCounts> GetSummaryAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new DashboardSummaryResponseCounts(
            Applications.Count,
            Applications.Count(x => x.Status == ApplicationStatus.Submitted),
            Applications.Count(x => x.Status == ApplicationStatus.Underwriting),
            Applications.Count(x => x.Status == ApplicationStatus.Approved),
            Applications.Count(x => x.Status == ApplicationStatus.Rejected)));
}

public sealed class InMemoryApplicationImageRepository : IApplicationImageRepository
{
    public List<ApplicationImage> Images { get; } = new();

    public Task<ApplicationImage?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Images.FirstOrDefault(x => x.Id == id));

    public Task<IReadOnlyList<ImageMetadata>> GetMetadataByApplicationIdAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ImageMetadata> metadata = Images
            .Where(x => x.ApplicationId == applicationId)
            .OrderBy(x => x.CreatedAt)
            .Select(x => new ImageMetadata(x.Id, x.ApplicationId, x.FileName, x.ContentType, x.FileSize, x.CreatedAt))
            .ToList();

        return Task.FromResult(metadata);
    }

    public Task<int> CountByApplicationIdAsync(Guid applicationId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Images.Count(x => x.ApplicationId == applicationId));

    public Task AddAsync(ApplicationImage image, CancellationToken cancellationToken = default)
    {
        Images.Add(image);
        return Task.CompletedTask;
    }

    public void Remove(ApplicationImage image) => Images.Remove(image);
}

/// <summary>Image validator stub: returns a fixed payload or throws a configured exception.</summary>
public sealed class StubImageValidator : IImageValidator
{
    private readonly Exception? _exception;

    private StubImageValidator(byte[] content, string contentType, Exception? exception)
    {
        Content = content;
        ContentType = contentType;
        _exception = exception;
    }

    public byte[] Content { get; }

    public string ContentType { get; }

    public int Calls { get; private set; }

    public static StubImageValidator Returning(byte[] content, string contentType = "image/png") =>
        new(content, contentType, null);

    public static StubImageValidator Throwing(Exception exception) =>
        new(Array.Empty<byte>(), string.Empty, exception);

    public Task<(byte[] Content, string ContentType)> ValidateAndReadAsync(
        Stream stream,
        string fileName,
        string? declaredContentType,
        long length,
        CancellationToken cancellationToken = default)
    {
        Calls++;
        return _exception is not null
            ? Task.FromException<(byte[] Content, string ContentType)>(_exception)
            : Task.FromResult((Content, ContentType));
    }
}
