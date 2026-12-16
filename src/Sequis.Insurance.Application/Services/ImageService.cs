using Microsoft.Extensions.Logging;
using Sequis.Insurance.Application.DTOs;
using Sequis.Insurance.Application.Interfaces;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.Application.Services;

public record ImageContent(byte[] Data, string ContentType, string FileName);

public interface IImageService
{
    Task<ImageMetadataResponse> UploadAsync(
        Guid applicationId,
        Stream stream,
        string fileName,
        string? contentType,
        long length,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ImageMetadataResponse>> GetByApplicationIdAsync(Guid applicationId, CancellationToken cancellationToken = default);

    Task<ImageContent> GetContentAsync(Guid imageId, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid imageId, CancellationToken cancellationToken = default);
}

public class ImageService : IImageService
{
    private readonly IApplicationImageRepository _images;
    private readonly IInsuranceApplicationRepository _applications;
    private readonly IImageValidator _validator;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<ImageService> _logger;

    public ImageService(
        IApplicationImageRepository images,
        IInsuranceApplicationRepository applications,
        IImageValidator validator,
        IUnitOfWork unitOfWork,
        IDateTimeProvider clock,
        ILogger<ImageService> logger)
    {
        _images = images;
        _applications = applications;
        _validator = validator;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _logger = logger;
    }

    public async Task<ImageMetadataResponse> UploadAsync(
        Guid applicationId,
        Stream stream,
        string fileName,
        string? contentType,
        long length,
        CancellationToken cancellationToken = default)
    {
        var application = await _applications.GetByIdAsync(applicationId, cancellationToken)
                          ?? throw NotFoundException.For("Application", applicationId);

        var (content, detectedContentType) = await _validator.ValidateAndReadAsync(
            stream, fileName, contentType, length, cancellationToken);

        var image = ApplicationImage.Create(
            application.Id,
            SanitizeFileName(fileName),
            detectedContentType,
            content,
            _clock.UtcNow);

        await _images.AddAsync(image, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Image {ImageId} ({FileSize} bytes, {ContentType}) uploaded to application {ApplicationId}",
            image.Id, image.FileSize, image.ContentType, application.Id);

        return Map(image);
    }

    public async Task<IReadOnlyList<ImageMetadataResponse>> GetByApplicationIdAsync(Guid applicationId, CancellationToken cancellationToken = default)
    {
        _ = await _applications.GetByIdAsync(applicationId, cancellationToken)
            ?? throw NotFoundException.For("Application", applicationId);

        var images = await _images.GetMetadataByApplicationIdAsync(applicationId, cancellationToken);
        return images.Select(Map).ToList();
    }

    public async Task<ImageContent> GetContentAsync(Guid imageId, CancellationToken cancellationToken = default)
    {
        var image = await _images.GetByIdAsync(imageId, cancellationToken)
                    ?? throw NotFoundException.For("Image", imageId);

        return new ImageContent(image.ImageData, image.ContentType, image.FileName);
    }

    public async Task DeleteAsync(Guid imageId, CancellationToken cancellationToken = default)
    {
        var image = await _images.GetByIdAsync(imageId, cancellationToken)
                    ?? throw NotFoundException.For("Image", imageId);

        _images.Remove(image);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Image {ImageId} deleted", imageId);
    }

    private static ImageMetadataResponse Map(ApplicationImage image) =>
        Map(new ImageMetadata(image.Id, image.ApplicationId, image.FileName, image.ContentType, image.FileSize, image.CreatedAt));

    private static ImageMetadataResponse Map(ImageMetadata image) =>
        new(
            image.Id,
            image.ApplicationId,
            image.FileName,
            image.ContentType,
            image.FileSize,
            image.CreatedAt,
            $"/api/images/{image.Id}");

    /// <summary>Strips any path information a client may send and limits the stored name.</summary>
    private static string SanitizeFileName(string fileName)
    {
        // Both separators are handled explicitly so a Windows-style path is stripped even
        // when the API runs on Linux (where Path.GetFileName only knows '/').
        var name = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/')).Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            name = "image";
        }

        return name.Length <= 255 ? name : name[^255..];
    }
}
