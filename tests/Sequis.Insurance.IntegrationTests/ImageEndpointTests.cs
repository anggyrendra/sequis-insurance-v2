using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Sequis.Insurance.Application.DTOs;

namespace Sequis.Insurance.IntegrationTests;

/// <summary>Endpoints 10-13: image upload (multipart, magic bytes, 5 MB), listing, download and delete.</summary>
public class ImageEndpointTests : IClassFixture<ApiFactory>
{
    private const int FiveMegabytes = 5 * 1024 * 1024;

    private readonly ApiFactory _factory;
    private readonly HttpClient _client;

    public ImageEndpointTests(ApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateAdminClientAsync().GetAwaiter().GetResult();
    }

    // ------------------------------------------------------------------
    // 10. POST /api/applications/{id}/images
    // ------------------------------------------------------------------

    [Fact]
    public async Task Upload_Png_Returns201WithMetadata()
    {
        var application = await TestSupport.CreateApplicationAsync(_client);

        using var form = TestSupport.ImageForm(TestSupport.OnePixelPng, "photo.png", "image/png");
        using var response = await _client.PostAsync($"/api/applications/{application.Id}/images", form);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var json = await response.ReadJsonAsync();
        Assert.True(Guid.TryParse(json.GetProperty("id").GetString(), out _));
        Assert.Equal(application.Id, json.GetProperty("applicationId").GetGuid());
        Assert.Equal("photo.png", json.GetProperty("fileName").GetString());
        Assert.Equal("image/png", json.GetProperty("contentType").GetString());
        Assert.Equal(TestSupport.OnePixelPng.Length, json.GetProperty("fileSize").GetInt64());
        Assert.EndsWith("Z", json.GetProperty("createdAt").GetString()!);

        var url = json.GetProperty("url").GetString()!;
        Assert.Equal($"/api/images/{json.GetProperty("id").GetGuid()}", url);
    }

    [Fact]
    public async Task Upload_Jpeg_Returns201WithJpegContentType()
    {
        var application = await TestSupport.CreateApplicationAsync(_client);

        using var form = TestSupport.ImageForm(TestSupport.OnePixelJpeg, "photo.jpg", "image/jpeg");
        using var response = await _client.PostAsync($"/api/applications/{application.Id}/images", form);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var metadata = await response.ReadAsync<ImageMetadataResponse>();
        Assert.Equal("image/jpeg", metadata.ContentType);
    }

    [Fact]
    public async Task Upload_DetectsTheTypeFromMagicBytes_NotFromTheExtension()
    {
        var application = await TestSupport.CreateApplicationAsync(_client);

        // PNG bytes, misleading .jpg extension, but a truthful declared content type.
        using var form = TestSupport.ImageForm(TestSupport.OnePixelPng, "actually-a-png.jpg", "image/png");
        using var response = await _client.PostAsync($"/api/applications/{application.Id}/images", form);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var metadata = await response.ReadAsync<ImageMetadataResponse>();
        Assert.Equal("image/png", metadata.ContentType);
    }

    [Fact]
    public async Task Upload_TextFilePretendingToBePng_Returns400()
    {
        var application = await TestSupport.CreateApplicationAsync(_client);
        var fake = Encoding.UTF8.GetBytes("this is definitely not an image");

        using var form = TestSupport.ImageForm(fake, "fake.png", "image/png");
        using var response = await _client.PostAsync($"/api/applications/{application.Id}/images", form);

        var problem = await TestSupport.AssertProblemAsync(response, StatusCodes.Status400BadRequest);
        Assert.Equal("Unsupported file.", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Upload_Pdf_Returns400()
    {
        var application = await TestSupport.CreateApplicationAsync(_client);
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n%not an image\n");

        using var form = TestSupport.ImageForm(pdf, "document.pdf", "application/pdf");
        using var response = await _client.PostAsync($"/api/applications/{application.Id}/images", form);

        await TestSupport.AssertProblemAsync(response, StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task Upload_DeclaredTypeContradictingTheContent_Returns400()
    {
        var application = await TestSupport.CreateApplicationAsync(_client);

        using var form = TestSupport.ImageForm(TestSupport.OnePixelPng, "photo.png", "image/jpeg");
        using var response = await _client.PostAsync($"/api/applications/{application.Id}/images", form);

        await TestSupport.AssertProblemAsync(response, StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task Upload_FileLargerThanFiveMegabytes_Returns413()
    {
        var application = await TestSupport.CreateApplicationAsync(_client);

        var oversized = new byte[FiveMegabytes + 1];
        TestSupport.OnePixelPng.CopyTo(oversized, 0);

        using var form = TestSupport.ImageForm(oversized, "huge.png", "image/png");
        using var response = await _client.PostAsync($"/api/applications/{application.Id}/images", form);

        var problem = await TestSupport.AssertProblemAsync(response, StatusCodes.Status413PayloadTooLarge);
        Assert.Equal("Payload too large.", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Upload_ExactlyFiveMegabytes_IsAccepted()
    {
        var application = await TestSupport.CreateApplicationAsync(_client);

        var atLimit = new byte[FiveMegabytes];
        TestSupport.OnePixelPng.CopyTo(atLimit, 0);

        using var form = TestSupport.ImageForm(atLimit, "limit.png", "image/png");
        using var response = await _client.PostAsync($"/api/applications/{application.Id}/images", form);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Upload_ToAnUnknownApplication_Returns404()
    {
        using var form = TestSupport.ImageForm(TestSupport.OnePixelPng, "photo.png", "image/png");
        using var response = await _client.PostAsync($"/api/applications/{Guid.NewGuid()}/images", form);

        await TestSupport.AssertProblemAsync(response, StatusCodes.Status404NotFound);
    }

    [Fact]
    public async Task Upload_WithoutAFile_Returns400WithFileError()
    {
        var application = await TestSupport.CreateApplicationAsync(_client);

        using var form = new MultipartFormDataContent
        {
            { new StringContent("not a file"), "description" }
        };
        using var response = await _client.PostAsync($"/api/applications/{application.Id}/images", form);

        await TestSupport.AssertValidationProblemAsync(response, "file");
    }

    // ------------------------------------------------------------------
    // 11. GET /api/applications/{id}/images
    // ------------------------------------------------------------------

    [Fact]
    public async Task List_ReturnsMetadataWrappedInDataArray_WithoutBinaryContent()
    {
        var application = await TestSupport.CreateApplicationAsync(_client);

        using (var first = TestSupport.ImageForm(TestSupport.OnePixelPng, "a.png", "image/png"))
        using (var upload1 = await _client.PostAsync($"/api/applications/{application.Id}/images", first))
        {
            Assert.Equal(HttpStatusCode.Created, upload1.StatusCode);
        }

        using (var second = TestSupport.ImageForm(TestSupport.OnePixelJpeg, "b.jpg", "image/jpeg"))
        using (var upload2 = await _client.PostAsync($"/api/applications/{application.Id}/images", second))
        {
            Assert.Equal(HttpStatusCode.Created, upload2.StatusCode);
        }

        using var response = await _client.GetAsync($"/api/applications/{application.Id}/images");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.ReadJsonAsync();
        var data = json.GetProperty("data");
        Assert.Equal(JsonValueKind.Array, data.ValueKind);
        Assert.Equal(2, data.GetArrayLength());

        foreach (var item in data.EnumerateArray())
        {
            Assert.True(item.TryGetProperty("id", out _));
            Assert.True(item.TryGetProperty("fileName", out _));
            Assert.True(item.TryGetProperty("contentType", out _));
            Assert.True(item.TryGetProperty("fileSize", out _));
            Assert.True(item.TryGetProperty("createdAt", out _));
            Assert.True(item.TryGetProperty("url", out _));

            // The binary payload must never be inlined in the JSON.
            Assert.False(item.TryGetProperty("imageData", out _));
            Assert.False(item.TryGetProperty("data", out _));
        }
    }

    [Fact]
    public async Task List_ForAnApplicationWithoutImages_ReturnsEmptyDataArray()
    {
        var application = await TestSupport.CreateApplicationAsync(_client);

        using var response = await _client.GetAsync($"/api/applications/{application.Id}/images");
        var json = await response.ReadJsonAsync();

        Assert.Empty(json.GetProperty("data").EnumerateArray());
    }

    [Fact]
    public async Task List_ForAnUnknownApplication_Returns404()
    {
        using var response = await _client.GetAsync($"/api/applications/{Guid.NewGuid()}/images");
        await TestSupport.AssertProblemAsync(response, StatusCodes.Status404NotFound);
    }

    // ------------------------------------------------------------------
    // 12. GET /api/images/{imageId}
    // ------------------------------------------------------------------

    [Fact]
    public async Task GetContent_ReturnsTheExactOriginalBytes()
    {
        var application = await TestSupport.CreateApplicationAsync(_client);

        ImageMetadataResponse metadata;
        using (var form = TestSupport.ImageForm(TestSupport.OnePixelPng, "original.png", "image/png"))
        using (var upload = await _client.PostAsync($"/api/applications/{application.Id}/images", form))
        {
            Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
            metadata = await upload.ReadAsync<ImageMetadataResponse>();
        }

        using var response = await _client.GetAsync($"/api/images/{metadata.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);

        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(TestSupport.OnePixelPng, bytes);
    }

    [Fact]
    public async Task GetContent_UnknownImage_Returns404()
    {
        using var response = await _client.GetAsync($"/api/images/{Guid.NewGuid()}");
        await TestSupport.AssertProblemAsync(response, StatusCodes.Status404NotFound);
    }

    // ------------------------------------------------------------------
    // 13. DELETE /api/images/{imageId}
    // ------------------------------------------------------------------

    [Fact]
    public async Task Delete_RemovesTheImage_AndThenReturns404()
    {
        var application = await TestSupport.CreateApplicationAsync(_client);

        ImageMetadataResponse metadata;
        using (var form = TestSupport.ImageForm(TestSupport.OnePixelPng, "delete-me.png", "image/png"))
        using (var upload = await _client.PostAsync($"/api/applications/{application.Id}/images", form))
        {
            metadata = await upload.ReadAsync<ImageMetadataResponse>();
        }

        using var delete = await _client.DeleteAsync($"/api/images/{metadata.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        using var content = await _client.GetAsync($"/api/images/{metadata.Id}");
        await TestSupport.AssertProblemAsync(content, StatusCodes.Status404NotFound);

        using var deleteAgain = await _client.DeleteAsync($"/api/images/{metadata.Id}");
        await TestSupport.AssertProblemAsync(deleteAgain, StatusCodes.Status404NotFound);

        using var list = await _client.GetAsync($"/api/applications/{application.Id}/images");
        var json = await list.ReadJsonAsync();
        Assert.Empty(json.GetProperty("data").EnumerateArray());
    }

    [Fact]
    public async Task Delete_UnknownImage_Returns404()
    {
        using var response = await _client.DeleteAsync($"/api/images/{Guid.NewGuid()}");
        await TestSupport.AssertProblemAsync(response, StatusCodes.Status404NotFound);
    }

    [Fact]
    public async Task DeletingAnApplicationAlsoRemovesItsImages()
    {
        var application = await TestSupport.CreateApplicationAsync(_client);

        ImageMetadataResponse metadata;
        using (var form = TestSupport.ImageForm(TestSupport.OnePixelPng, "cascade.png", "image/png"))
        using (var upload = await _client.PostAsync($"/api/applications/{application.Id}/images", form))
        {
            metadata = await upload.ReadAsync<ImageMetadataResponse>();
        }

        using (var delete = await _client.DeleteAsync($"/api/applications/{application.Id}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        }

        using var content = await _client.GetAsync($"/api/images/{metadata.Id}");
        await TestSupport.AssertProblemAsync(content, StatusCodes.Status404NotFound);
    }
}
