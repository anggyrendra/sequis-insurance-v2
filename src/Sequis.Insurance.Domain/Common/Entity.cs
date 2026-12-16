namespace Sequis.Insurance.Domain.Common;

/// <summary>
/// Base class for all persisted entities. Provides identity and audit timestamps.
/// </summary>
public abstract class Entity
{
    public Guid Id { get; protected set; } = Guid.NewGuid();

    public DateTime CreatedAt { get; protected set; }

    public DateTime? UpdatedAt { get; protected set; }

    public void SetCreatedAt(DateTime utcNow) => CreatedAt = utcNow;

    public void SetUpdatedAt(DateTime utcNow) => UpdatedAt = utcNow;
}
