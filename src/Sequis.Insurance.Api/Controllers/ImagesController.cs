using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sequis.Insurance.Api.Http;
using Sequis.Insurance.Application.DTOs;
using Sequis.Insurance.Application.Services;

namespace Sequis.Insurance.Api.Controllers;

/// <summary>
/// Image management for insurance applications. All endpoints require a valid access token.
/// </summary>
[ApiController]
[Authorize]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
public class ImagesController : ControllerBase
{
    private const long MaxUploadBytes = 10 * 1024 * 1024; // transport ceiling; 5 MB rule in ImageValidator

    private readonly IImageService _images;

    public ImagesController(IImageService images) => _images = images;

    /// <summary>Uploads a JPG or PNG image (max 5 MB) for an application.</summary>
    /// <remarks>The binary content is stored in PostgreSQL (BYTEA) and validated by magic bytes.</remarks>
    /// <response code="201">The image was stored.</response>
    /// <response code="400">No file supplied, or the file is not a valid JPG/PNG.</response>
    /// <response code="404">No application exists with the supplied id.</response>
    /// <response code="413">The file exceeds 5 MB.</response>
    [HttpPost("api/applications/{id:guid}/images")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxUploadBytes)]
    [Produces("application/json")]
    [ProducesResponseType(typeof(ImageMetadataResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Upload(Guid id, IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return ProblemJsonResult.Validation(
                new Dictionary<string, string[]>
                {
                    ["file"] = new[] { "A file is required in the 'file' multipart field." }
                },
                HttpContext);
        }

        await using var stream = file.OpenReadStream();
        var created = await _images.UploadAsync(
            id,
            stream,
            file.FileName,
            file.ContentType,
            file.Length,
            cancellationToken);

        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>Lists the image metadata of an application (without the binary payload).</summary>
    /// <response code="200">The image metadata collection.</response>
    /// <response code="404">No application exists with the supplied id.</response>
    [HttpGet("api/applications/{id:guid}/images")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByApplication(Guid id, CancellationToken cancellationToken)
    {
        var images = await _images.GetByApplicationIdAsync(id, cancellationToken);
        return Ok(new { data = images });
    }

    /// <summary>Returns the original binary content of an image.</summary>
    /// <response code="200">The image content with its original content type.</response>
    /// <response code="404">No image exists with the supplied id.</response>
    [HttpGet("api/images/{imageId:guid}")]
    [Produces("image/jpeg", "image/png")]
    [ProducesResponseType(typeof(FileResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetContent(Guid imageId, CancellationToken cancellationToken)
    {
        var image = await _images.GetContentAsync(imageId, cancellationToken);
        Response.Headers.CacheControl = "private, max-age=300";
        return File(image.Data, image.ContentType, image.FileName, enableRangeProcessing: true);
    }

    /// <summary>Deletes an image.</summary>
    /// <response code="204">The image was deleted.</response>
    /// <response code="404">No image exists with the supplied id.</response>
    [HttpDelete("api/images/{imageId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid imageId, CancellationToken cancellationToken)
    {
        await _images.DeleteAsync(imageId, cancellationToken);
        return NoContent();
    }
}
