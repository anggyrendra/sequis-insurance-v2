using Sequis.Insurance.Domain.Common;
using Sequis.Insurance.Domain.Enums;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.Domain.Entities;

/// <summary>
/// Insurance application aggregate root.
/// </summary>
public class InsuranceApplication : Entity
{
    public string ApplicationNumber { get; private set; } = string.Empty;

    public string CustomerName { get; private set; } = string.Empty;

    public string ProductCode { get; private set; } = string.Empty;

    public decimal Premium { get; private set; }

    public ApplicationStatus Status { get; private set; } = ApplicationStatus.Submitted;

    public ICollection<ApplicationImage> Images { get; private set; } = new List<ApplicationImage>();

    private InsuranceApplication()
    {
    }

    public static InsuranceApplication Create(
        string applicationNumber,
        string customerName,
        string productCode,
        decimal premium,
        DateTime utcNow)
    {
        var application = new InsuranceApplication
        {
            ApplicationNumber = (applicationNumber ?? string.Empty).Trim(),
            CustomerName = (customerName ?? string.Empty).Trim(),
            ProductCode = (productCode ?? string.Empty).Trim(),
            Premium = decimal.Round(premium, 2, MidpointRounding.AwayFromZero),
            Status = ApplicationStatus.Submitted
        };
        application.SetCreatedAt(utcNow);
        return application;
    }

    /// <summary>
    /// Applies updated values. Status is only changed when explicitly requested and the
    /// transition is allowed by <see cref="ApplicationStatusRules"/>.
    /// </summary>
    public void Update(
        string applicationNumber,
        string customerName,
        string productCode,
        decimal premium,
        ApplicationStatus? status,
        DateTime utcNow)
    {
        ApplicationNumber = (applicationNumber ?? string.Empty).Trim();
        CustomerName = (customerName ?? string.Empty).Trim();
        ProductCode = (productCode ?? string.Empty).Trim();
        Premium = decimal.Round(premium, 2, MidpointRounding.AwayFromZero);

        if (status.HasValue && status.Value != Status)
        {
            ChangeStatus(status.Value, utcNow);
        }

        SetUpdatedAt(utcNow);
    }

    public void ChangeStatus(ApplicationStatus target, DateTime utcNow)
    {
        if (target == Status)
        {
            return;
        }

        if (!ApplicationStatusRules.CanTransition(Status, target))
        {
            throw new BusinessRuleException(
                $"Invalid status transition from '{Status}' to '{target}'. Allowed next status(es): " +
                $"{string.Join(", ", ApplicationStatusRules.AllowedFrom(Status))}.");
        }

        Status = target;
        SetUpdatedAt(utcNow);
    }
}
