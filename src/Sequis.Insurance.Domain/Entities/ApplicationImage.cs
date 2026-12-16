using Sequis.Insurance.Domain.Common;

namespace Sequis.Insurance.Domain.Entities;

/// <summary>
/// Binary image attached to an insurance application. The bytes are stored in PostgreSQL
/// (BYTEA column) as required by the assignment.
/// </summary>
public class ApplicationImage : Entity
{
    public Guid ApplicationId { get; private set; }

    public InsuranceApplication? Application { get; private set; }

    public string FileName { get; private set; } = string.Empty;

    public string ContentType { get; private set; } = string.Empty;

    public long FileSize { get; private set; }

    public byte[] ImageData { get; private set; } = Array.Empty<byte>();

    private ApplicationImage()
    {
    }

    public static ApplicationImage Create(
        Guid applicationId,
        string fileName,
        string contentType,
        byte[] imageData,
        DateTime utcNow)
    {
        var image = new ApplicationImage
        {
            ApplicationId = applicationId,
            FileName = fileName,
            ContentType = contentType,
            FileSize = imageData.LongLength,
            ImageData = imageData
        };
        image.SetCreatedAt(utcNow);
        return image;
    }
}
