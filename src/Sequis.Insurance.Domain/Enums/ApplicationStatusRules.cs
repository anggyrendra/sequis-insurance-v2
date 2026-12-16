namespace Sequis.Insurance.Domain.Enums;

/// <summary>
/// Central definition of the allowed status transitions for an insurance application.
/// Keeping the rules in the domain layer guarantees a single source of truth that is
/// reused by the API, the services and the unit tests.
/// </summary>
public static class ApplicationStatusRules
{
    /// <summary>
    /// Submitted  -> Underwriting, Rejected
    /// Underwriting -> Approved, Rejected
    /// Approved   -> (terminal)
    /// Rejected   -> (terminal)
    /// </summary>
    private static readonly IReadOnlyDictionary<ApplicationStatus, ApplicationStatus[]> AllowedTransitions =
        new Dictionary<ApplicationStatus, ApplicationStatus[]>
        {
            [ApplicationStatus.Submitted] = new[] { ApplicationStatus.Underwriting, ApplicationStatus.Rejected },
            [ApplicationStatus.Underwriting] = new[] { ApplicationStatus.Approved, ApplicationStatus.Rejected },
            [ApplicationStatus.Approved] = Array.Empty<ApplicationStatus>(),
            [ApplicationStatus.Rejected] = Array.Empty<ApplicationStatus>()
        };

    public static IReadOnlyCollection<ApplicationStatus> All { get; } =
        new[] { ApplicationStatus.Submitted, ApplicationStatus.Underwriting, ApplicationStatus.Approved, ApplicationStatus.Rejected };

    public static IReadOnlyCollection<ApplicationStatus> AllowedFrom(ApplicationStatus current) =>
        AllowedTransitions.TryGetValue(current, out var next) ? next : Array.Empty<ApplicationStatus>();

    /// <summary>
    /// A transition is valid when the target equals the current status (no-op) or when the
    /// target is explicitly listed as an allowed next status.
    /// </summary>
    public static bool CanTransition(ApplicationStatus current, ApplicationStatus target) =>
        current == target || AllowedFrom(current).Contains(target);

    public static bool IsTerminal(ApplicationStatus status) => AllowedFrom(status).Count == 0;

    /// <summary>
    /// Parses a status from its documented name (case-insensitive). Numeric values are
    /// rejected on purpose: the API contract is the set of names, and accepting "2" would
    /// make the payload ambiguous for clients.
    /// </summary>
    public static bool TryParseName(string? value, out ApplicationStatus status)
    {
        var candidate = (value ?? string.Empty).Trim();
        foreach (var known in All)
        {
            if (string.Equals(known.ToString(), candidate, StringComparison.OrdinalIgnoreCase))
            {
                status = known;
                return true;
            }
        }

        status = default;
        return false;
    }
}
