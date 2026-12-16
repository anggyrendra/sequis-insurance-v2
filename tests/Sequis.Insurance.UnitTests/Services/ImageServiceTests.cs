using Microsoft.Extensions.Logging.Abstractions;
using Sequis.Insurance.Application.Services;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Exceptions;
using Sequis.Insurance.UnitTests.Fakes;

namespace Sequis.Insurance.UnitTests.Services;

public class ImageServiceTests
{
    private static readonly byte[] PngBytes = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02 };

    private sealed class Harness
    {
        public Harness(StubImageValidator? validator = null)
        {
            Clock = new FakeClock();
            Images = new InMemoryApplicationImageRepository();
            Applications = new InMemoryApplicationRepository();
            Validator = validator ?? StubImageValidator.Returning(PngBytes);
            UnitOfWork = new RecordingUnitOfWork();

            Application = InsuranceApplication.Create("APP-0001", "Budi", "LIFE-01", 100m, Clock.UtcNow);
            Applications.Applications.Add(Application);

            Service = new ImageService(
                Images,
                Applications,
                Validator,
                UnitOfWork,
                Clock,
                NullLogger<ImageService>.Instance);
        }

        public FakeClock Clock { get; }

        public InMemoryApplicationImageRepository Images { get; }

        public InMemoryApplicationRepository Applications { get; }

        public StubImageValidator Validator { get; }

        public RecordingUnitOfWork UnitOfWork { get; }

        public InsuranceApplication Application { get; }

        public ImageService Service { get; }
    }

    private static Stream Content() => new MemoryStream(PngBytes);

    // ------------------------------------------------------------------ upload

    [Fact]
    public async Task UploadAsync_StoresTheBinaryContentAndDetectedType()
    {
        var harness = new Harness();

        var response = await harness.Service.UploadAsync(
            harness.Application.Id, Content(), "ktp.png", "image/png", PngBytes.Length);

        Assert.Equal(harness.Application.Id, response.ApplicationId);
        Assert.Equal("ktp.png", response.FileName);
        Assert.Equal("image/png", response.ContentType);
        Assert.Equal(PngBytes.Length, response.FileSize);
        Assert.Equal($"/api/images/{response.Id}", response.Url);

        var stored = Assert.Single(harness.Images.Images);
        Assert.Equal(PngBytes, stored.ImageData);
        Assert.Equal(PngBytes.Length, stored.FileSize);
        Assert.Equal(1, harness.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task UploadAsync_WithUnknownApplication_ThrowsNotFound()
    {
        var harness = new Harness();

        await Assert.ThrowsAsync<NotFoundException>(() => harness.Service.UploadAsync(
            Guid.NewGuid(), Content(), "ktp.png", "image/png", PngBytes.Length));

        Assert.Empty(harness.Images.Images);
        Assert.Equal(0, harness.Validator.Calls);
    }

    [Theory]
    [InlineData("../../etc/passwd")]
    [InlineData(@"C:\Windows\System32\evil.png")]
    [InlineData("/var/tmp/photo.png")]
    public async Task UploadAsync_StripsAnyPathFromTheFileName(string fileName)
    {
        var harness = new Harness();

        var response = await harness.Service.UploadAsync(
            harness.Application.Id, Content(), fileName, "image/png", PngBytes.Length);

        Assert.DoesNotContain("/", response.FileName);
        Assert.DoesNotContain(@"\", response.FileName);
        Assert.Equal(Path.GetFileName(fileName.Replace('\\', '/')), response.FileName);
    }

    [Fact]
    public async Task UploadAsync_WithBlankFileName_FallsBackToADefault()
    {
        var harness = new Harness();

        var response = await harness.Service.UploadAsync(
            harness.Application.Id, Content(), "   ", "image/png", PngBytes.Length);

        Assert.Equal("image", response.FileName);
    }

    [Fact]
    public async Task UploadAsync_PropagatesValidationFailures()
    {
        var harness = new Harness(StubImageValidator.Throwing(new UnsupportedFileTypeException("Unsupported file format.")));

        await Assert.ThrowsAsync<UnsupportedFileTypeException>(() => harness.Service.UploadAsync(
            harness.Application.Id, Content(), "fake.png", "image/png", PngBytes.Length));

        Assert.Empty(harness.Images.Images);
    }

    [Fact]
    public async Task UploadAsync_PropagatesPayloadTooLarge()
    {
        var harness = new Harness(StubImageValidator.Throwing(new PayloadTooLargeException("Too large.")));

        await Assert.ThrowsAsync<PayloadTooLargeException>(() => harness.Service.UploadAsync(
            harness.Application.Id, Content(), "big.png", "image/png", 6 * 1024 * 1024));

        Assert.Empty(harness.Images.Images);
    }

    // -------------------------------------------------------------------- list

    [Fact]
    public async Task GetByApplicationIdAsync_ReturnsMetadataOnly()
    {
        var harness = new Harness();
        await harness.Service.UploadAsync(harness.Application.Id, Content(), "a.png", "image/png", PngBytes.Length);
        await harness.Service.UploadAsync(harness.Application.Id, Content(), "b.png", "image/png", PngBytes.Length);

        var images = await harness.Service.GetByApplicationIdAsync(harness.Application.Id);

        Assert.Equal(2, images.Count);
        Assert.All(images, image => Assert.Equal(harness.Application.Id, image.ApplicationId));
        Assert.Equal(new[] { "a.png", "b.png" }, images.Select(x => x.FileName));
    }

    [Fact]
    public async Task GetByApplicationIdAsync_WithUnknownApplication_ThrowsNotFound()
    {
        var harness = new Harness();

        await Assert.ThrowsAsync<NotFoundException>(
            () => harness.Service.GetByApplicationIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetByApplicationIdAsync_WithNoImages_ReturnsAnEmptyList()
    {
        var harness = new Harness();

        var images = await harness.Service.GetByApplicationIdAsync(harness.Application.Id);

        Assert.Empty(images);
    }

    // ----------------------------------------------------------------- content

    [Fact]
    public async Task GetContentAsync_ReturnsTheExactBytes()
    {
        var harness = new Harness();
        var uploaded = await harness.Service.UploadAsync(
            harness.Application.Id, Content(), "ktp.png", "image/png", PngBytes.Length);

        var content = await harness.Service.GetContentAsync(uploaded.Id);

        Assert.Equal(PngBytes, content.Data);
        Assert.Equal("image/png", content.ContentType);
        Assert.Equal("ktp.png", content.FileName);
    }

    [Fact]
    public async Task GetContentAsync_WithUnknownImage_ThrowsNotFound()
    {
        var harness = new Harness();

        await Assert.ThrowsAsync<NotFoundException>(() => harness.Service.GetContentAsync(Guid.NewGuid()));
    }

    // ------------------------------------------------------------------ delete

    [Fact]
    public async Task DeleteAsync_RemovesTheImage()
    {
        var harness = new Harness();
        var uploaded = await harness.Service.UploadAsync(
            harness.Application.Id, Content(), "ktp.png", "image/png", PngBytes.Length);

        await harness.Service.DeleteAsync(uploaded.Id);

        Assert.Empty(harness.Images.Images);
        await Assert.ThrowsAsync<NotFoundException>(() => harness.Service.GetContentAsync(uploaded.Id));
    }

    [Fact]
    public async Task DeleteAsync_WithUnknownImage_ThrowsNotFound()
    {
        var harness = new Harness();

        await Assert.ThrowsAsync<NotFoundException>(() => harness.Service.DeleteAsync(Guid.NewGuid()));
    }
}
