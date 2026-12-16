namespace Sequis.Insurance.Domain.Enums;

/// <summary>
/// Lifecycle status of an insurance application.
/// </summary>
public enum ApplicationStatus
{
    Submitted = 0,
    Underwriting = 1,
    Approved = 2,
    Rejected = 3
}
