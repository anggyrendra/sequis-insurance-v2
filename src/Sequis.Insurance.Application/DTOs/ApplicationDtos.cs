namespace Sequis.Insurance.Application.DTOs;

public record CreateApplicationRequest(
    string? ApplicationNumber,
    string? CustomerName,
    string? ProductCode,
    decimal? Premium);

/// <summary>
/// Same fields as create plus an optional status. The status is a string so an invalid value
/// is reported as a normal validation error (HTTP 400 with an "errors" object).
/// </summary>
public record UpdateApplicationRequest(
    string? ApplicationNumber,
    string? CustomerName,
    string? ProductCode,
    decimal? Premium,
    string? Status);

public record ApplicationResponse(
    Guid Id,
    string ApplicationNumber,
    string CustomerName,
    string ProductCode,
    decimal Premium,
    string Status,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

public record DashboardSummaryResponse(
    int TotalApplications,
    int Submitted,
    int Underwriting,
    int Approved,
    int Rejected);

public record ImageMetadataResponse(
    Guid Id,
    Guid ApplicationId,
    string FileName,
    string ContentType,
    long FileSize,
    DateTime CreatedAt,
    string Url);
