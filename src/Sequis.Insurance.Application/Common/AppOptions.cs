namespace Sequis.Insurance.Application.Common;

/// <summary>
/// Upload constraints shared by the validator and the API (multipart limits).
/// </summary>
public sealed class ImageOptions
{
    public const string SectionName = "ImageStorage";

    public long MaxFileSizeBytes { get; set; } = 5 * 1024 * 1024;

    public string[] AllowedContentTypes { get; set; } = { "image/jpeg", "image/png" };

    public string[] AllowedExtensions { get; set; } = { ".jpg", ".jpeg", ".png" };
}

public sealed class PasswordPolicyOptions
{
    public const string SectionName = "PasswordPolicy";

    public int MinLength { get; set; } = 8;

    public int MaxLength { get; set; } = 128;

    public bool RequireLetter { get; set; } = true;

    public bool RequireDigit { get; set; } = true;
}
