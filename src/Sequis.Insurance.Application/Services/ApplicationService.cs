using Microsoft.Extensions.Logging;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Application.DTOs;
using Sequis.Insurance.Application.Interfaces;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Enums;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.Application.Services;

public interface IApplicationService
{
    Task<ApplicationResponse> CreateAsync(CreateApplicationRequest request, CancellationToken cancellationToken = default);

    Task<PagedResult<ApplicationResponse>> GetPagedAsync(ApplicationQuery query, CancellationToken cancellationToken = default);

    Task<ApplicationResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApplicationResponse> UpdateAsync(Guid id, UpdateApplicationRequest request, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    Task<DashboardSummaryResponse> GetSummaryAsync(CancellationToken cancellationToken = default);
}

public class ApplicationService : IApplicationService
{
    private readonly IInsuranceApplicationRepository _applications;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<ApplicationService> _logger;

    public ApplicationService(
        IInsuranceApplicationRepository applications,
        IUnitOfWork unitOfWork,
        IDateTimeProvider clock,
        ILogger<ApplicationService> logger)
    {
        _applications = applications;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _logger = logger;
    }

    public async Task<ApplicationResponse> CreateAsync(CreateApplicationRequest request, CancellationToken cancellationToken = default)
    {
        var applicationNumber = (request.ApplicationNumber ?? string.Empty).Trim();

        if (await _applications.ExistsByNumberAsync(applicationNumber, null, cancellationToken))
        {
            throw new ConflictException($"Application number '{applicationNumber}' already exists.");
        }

        var application = InsuranceApplication.Create(
            applicationNumber,
            request.CustomerName!,
            request.ProductCode!,
            request.Premium!.Value,
            _clock.UtcNow);

        await _applications.AddAsync(application, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Application {ApplicationId} ({ApplicationNumber}) created", application.Id, application.ApplicationNumber);
        return Map(application);
    }

    public async Task<PagedResult<ApplicationResponse>> GetPagedAsync(ApplicationQuery query, CancellationToken cancellationToken = default)
    {
        var page = await _applications.GetPagedAsync(query, cancellationToken);
        var items = page.Data.Select(Map).ToList();
        return PagedResult<ApplicationResponse>.Create(items, page.Page, page.PageSize, page.TotalItems);
    }

    public async Task<ApplicationResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var application = await _applications.GetByIdAsync(id, cancellationToken)
                          ?? throw NotFoundException.For("Application", id);
        return Map(application);
    }

    public async Task<ApplicationResponse> UpdateAsync(Guid id, UpdateApplicationRequest request, CancellationToken cancellationToken = default)
    {
        var application = await _applications.GetByIdAsync(id, cancellationToken)
                          ?? throw NotFoundException.For("Application", id);

        var applicationNumber = (request.ApplicationNumber ?? string.Empty).Trim();
        if (!string.Equals(applicationNumber, application.ApplicationNumber, StringComparison.Ordinal)
            && await _applications.ExistsByNumberAsync(applicationNumber, id, cancellationToken))
        {
            throw new ConflictException($"Application number '{applicationNumber}' already exists.");
        }

        ApplicationStatus? targetStatus = null;
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (!ApplicationStatusRules.TryParseName(request.Status, out var parsed))
            {
                throw new BusinessRuleException(
                    $"Unknown status '{request.Status}'. Allowed values: {string.Join(", ", ApplicationStatusRules.All)}.");
            }

            targetStatus = parsed;
        }

        application.Update(
            applicationNumber,
            request.CustomerName!,
            request.ProductCode!,
            request.Premium!.Value,
            targetStatus,
            _clock.UtcNow);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Application {ApplicationId} updated (status {Status})", application.Id, application.Status);
        return Map(application);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var application = await _applications.GetByIdAsync(id, cancellationToken)
                          ?? throw NotFoundException.For("Application", id);

        _applications.Remove(application);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Application {ApplicationId} deleted", id);
    }

    public async Task<DashboardSummaryResponse> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        var counts = await _applications.GetSummaryAsync(cancellationToken);
        return new DashboardSummaryResponse(
            counts.Total,
            counts.Submitted,
            counts.Underwriting,
            counts.Approved,
            counts.Rejected);
    }

    internal static ApplicationResponse Map(InsuranceApplication application) =>
        new(
            application.Id,
            application.ApplicationNumber,
            application.CustomerName,
            application.ProductCode,
            application.Premium,
            application.Status.ToString(),
            application.CreatedAt,
            application.UpdatedAt);
}
