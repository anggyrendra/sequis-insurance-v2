using Microsoft.EntityFrameworkCore;
using Sequis.Insurance.Application.Interfaces;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Infrastructure.Persistence;

namespace Sequis.Insurance.Infrastructure.Repositories;

public class ApplicationImageRepository : IApplicationImageRepository
{
    private readonly InsuranceDbContext _context;

    public ApplicationImageRepository(InsuranceDbContext context) => _context = context;

    public Task<ApplicationImage?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _context.ApplicationImages.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ImageMetadata>> GetMetadataByApplicationIdAsync(Guid applicationId, CancellationToken cancellationToken = default) =>
        await _context.ApplicationImages
            .AsNoTracking()
            // Explicit projection: the BYTEA payload is never transferred for list queries.
            .Where(x => x.ApplicationId == applicationId)
            .OrderBy(x => x.CreatedAt)
            .Select(x => new ImageMetadata(x.Id, x.ApplicationId, x.FileName, x.ContentType, x.FileSize, x.CreatedAt))
            .ToListAsync(cancellationToken);

    public Task<int> CountByApplicationIdAsync(Guid applicationId, CancellationToken cancellationToken = default) =>
        _context.ApplicationImages.CountAsync(x => x.ApplicationId == applicationId, cancellationToken);

    public async Task AddAsync(ApplicationImage image, CancellationToken cancellationToken = default) =>
        await _context.ApplicationImages.AddAsync(image, cancellationToken);

    public void Remove(ApplicationImage image) => _context.ApplicationImages.Remove(image);
}
