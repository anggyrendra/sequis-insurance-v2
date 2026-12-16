using Microsoft.Extensions.Options;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Application.Interfaces;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.Infrastructure.Services;

/// <summary>
/// Validates uploaded images by inspecting the real file signature (magic bytes) instead of
/// trusting the extension or the client-provided content type.
/// </summary>
public class ImageValidator : IImageValidator
{
    private static readonly byte[] JpegSignature = { 0xFF, 0xD8, 0xFF };
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    private readonly ImageOptions _options;

    public ImageValidator(IOptions<ImageOptions> options) => _options = options.Value;

    public async Task<(byte[] Content, string ContentType)> ValidateAndReadAsync(
        Stream stream,
        string fileName,
        string? declaredContentType,
        long length,
        CancellationToken cancellationToken = default)
    {
        if (stream is null || !stream.CanRead)
        {
            throw new UnsupportedFileTypeException("The uploaded file could not be read.");
        }

        var maxSize = _options.MaxFileSizeBytes;

        if (length > maxSize)
        {
            throw new PayloadTooLargeException($"The uploaded image exceeds the maximum allowed size of {maxSize / (1024 * 1024)} MB.");
        }

        // Read with a hard cap so a lying Content-Length cannot exhaust memory.
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        long total = 0;
        int read;

        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            total += read;
            if (total > maxSize)
            {
                throw new PayloadTooLargeException($"The uploaded image exceeds the maximum allowed size of {maxSize / (1024 * 1024)} MB.");
            }

            buffer.Write(chunk, 0, read);
        }

        if (total == 0)
        {
            throw new UnsupportedFileTypeException("The uploaded file is empty.");
        }

        var content = buffer.ToArray();
        var detectedContentType = DetectContentType(content)
            ?? throw new UnsupportedFileTypeException("Unsupported file format. Only JPG, JPEG and PNG images are allowed.");

        // If the client sent a content type, it must be consistent with the real content.
        if (!string.IsNullOrWhiteSpace(declaredContentType)
            && !string.Equals(declaredContentType, "application/octet-stream", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(declaredContentType, detectedContentType, StringComparison.OrdinalIgnoreCase)
            && !(detectedContentType == "image/jpeg" && declaredContentType.Equals("image/jpg", StringComparison.OrdinalIgnoreCase)))
        {
            throw new UnsupportedFileTypeException(
                $"The declared content type '{declaredContentType}' does not match the actual file content ({detectedContentType}).");
        }

        return (content, detectedContentType);
    }

    internal static string? DetectContentType(ReadOnlySpan<byte> content)
    {
        if (content.Length >= PngSignature.Length && content[..PngSignature.Length].SequenceEqual(PngSignature))
        {
            return "image/png";
        }

        if (content.Length >= JpegSignature.Length && content[..JpegSignature.Length].SequenceEqual(JpegSignature))
        {
            return "image/jpeg";
        }

        return null;
    }
}
