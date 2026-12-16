using Microsoft.EntityFrameworkCore;
using Sequis.Insurance.Application.Interfaces;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Infrastructure.Persistence;

namespace Sequis.Insurance.Infrastructure.Repositories;

public class RefreshTokenRepository : IRefreshTokenRepository
{
    private readonly InsuranceDbContext _context;

    public RefreshTokenRepository(InsuranceDbContext context) => _context = context;

    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        _context.RefreshTokens.FirstOrDefaultAsync(x => x.TokenHash == tokenHash, cancellationToken);

    public async Task AddAsync(RefreshToken token, CancellationToken cancellationToken = default) =>
        await _context.RefreshTokens.AddAsync(token, cancellationToken);

    public async Task RevokeAllForUserAsync(Guid userId, DateTime utcNow, string reason, CancellationToken cancellationToken = default)
    {
        var activeTokens = await _context.RefreshTokens
            .Where(x => x.UserId == userId && x.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.Revoke(utcNow, reason);
        }
    }

    public async Task<int> DeleteExpiredAsync(DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var expired = await _context.RefreshTokens
            .Where(x => x.ExpiresAt < utcNow)
            .ToListAsync(cancellationToken);

        _context.RefreshTokens.RemoveRange(expired);
        return expired.Count;
    }
}
