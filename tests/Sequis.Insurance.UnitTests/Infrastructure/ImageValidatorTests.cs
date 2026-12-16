using Microsoft.Extensions.Options;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Domain.Exceptions;
using Sequis.Insurance.Infrastructure.Services;

namespace Sequis.Insurance.UnitTests.Infrastructure;

/// <summary>
/// The upload rule is "trust the bytes, not the extension", so every case here feeds a
/// payload whose declared name/type deliberately disagrees with its real signature.
/// </summary>
public class ImageValidatorTests
{
    private const long MaxBytes = 5 * 1024 * 1024;

    private static readonly byte[] PngHeader = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly byte[] JpegHeader = { 0xFF, 0xD8, 0xFF, 0xE0 };

    private static ImageValidator CreateValidator(long maxBytes = MaxBytes) =>
        new(Options.Create(new ImageOptions { MaxFileSizeBytes = maxBytes }));

    private static byte[] Png(int totalLength = 64)
    {
        var bytes = new byte[Math.Max(totalLength, PngHeader.Length)];
        PngHeader.CopyTo(bytes, 0);
        for (var i = PngHeader.Length; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(i % 251);
        }

        return bytes;
    }

    private static byte[] Jpeg(int totalLength = 64)
    {
        var bytes = new byte[Math.Max(totalLength, JpegHeader.Length)];
        JpegHeader.CopyTo(bytes, 0);
        for (var i = JpegHeader.Length; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(i % 251);
        }

        return bytes;
    }

    private static Stream Stream(byte[] bytes) => new MemoryStream(bytes);

    // ------------------------------------------------------------------ happy path

    [Fact]
    public async Task PngContent_IsDetectedFromMagicBytes()
    {
        var bytes = Png();

        var (content, contentType) = await CreateValidator().ValidateAndReadAsync(
            Stream(bytes), "photo.png", "image/png", bytes.Length);

        Assert.Equal("image/png", contentType);
        Assert.Equal(bytes, content);
    }

    [Fact]
    public async Task JpegContent_IsDetectedFromMagicBytes()
    {
        var bytes = Jpeg();

        var (content, contentType) = await CreateValidator().ValidateAndReadAsync(
            Stream(bytes), "photo.jpg", "image/jpeg", bytes.Length);

        Assert.Equal("image/jpeg", contentType);
        Assert.Equal(bytes, content);
    }

    [Fact]
    public async Task PngContentWithAJpgExtension_IsStillAccepted()
    {
        // The extension is irrelevant: only the bytes decide. The declared content type is
        // honest here, so the file is accepted and reported as PNG.
        var bytes = Png();

        var (_, contentType) = await CreateValidator().ValidateAndReadAsync(
            Stream(bytes), "renamed.jpg", "image/png", bytes.Length);

        Assert.Equal("image/png", contentType);
    }

    [Theory]
    [InlineData("image/jpg")]
    [InlineData("IMAGE/JPEG")]
    [InlineData("application/octet-stream")]
    [InlineData(null)]
    [InlineData("")]
    public async Task JpegWithAnEquivalentOrAbsentDeclaredType_IsAccepted(string? declared)
    {
        var bytes = Jpeg();

        var (_, contentType) = await CreateValidator().ValidateAndReadAsync(
            Stream(bytes), "photo.jpg", declared, bytes.Length);

        Assert.Equal("image/jpeg", contentType);
    }

    // ------------------------------------------------------------------- rejections

    [Theory]
    [InlineData("this is definitely not an image")]
    [InlineData("%PDF-1.7\n%âãÏÓ")]
    [InlineData("GIF89a")]
    [InlineData("BM")]
    public async Task NonImageContent_IsRejected(string payload)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(payload);

        var exception = await Assert.ThrowsAsync<UnsupportedFileTypeException>(() =>
            CreateValidator().ValidateAndReadAsync(Stream(bytes), "evil.png", "image/png", bytes.Length));

        Assert.Contains("Unsupported file format", exception.Message);
    }

    [Fact]
    public async Task EmptyFile_IsRejected()
    {
        var exception = await Assert.ThrowsAsync<UnsupportedFileTypeException>(() =>
            CreateValidator().ValidateAndReadAsync(Stream(Array.Empty<byte>()), "empty.png", "image/png", 0));

        Assert.Contains("empty", exception.Message);
    }

    [Fact]
    public async Task TruncatedPngSignature_IsRejected()
    {
        var bytes = new byte[] { 0x89, 0x50, 0x4E };

        await Assert.ThrowsAsync<UnsupportedFileTypeException>(() =>
            CreateValidator().ValidateAndReadAsync(Stream(bytes), "short.png", "image/png", bytes.Length));
    }

    [Fact]
    public async Task DeclaredContentTypeThatContradictsTheBytes_IsRejected()
    {
        var bytes = Png();

        var exception = await Assert.ThrowsAsync<UnsupportedFileTypeException>(() =>
            CreateValidator().ValidateAndReadAsync(Stream(bytes), "photo.png", "image/jpeg", bytes.Length));

        Assert.Contains("does not match", exception.Message);
    }

    [Fact]
    public async Task UnreadableStream_IsRejected()
    {
        using var stream = new WriteOnlyStream();

        var exception = await Assert.ThrowsAsync<UnsupportedFileTypeException>(() =>
            CreateValidator().ValidateAndReadAsync(stream, "photo.png", "image/png", 64));

        Assert.Contains("could not be read", exception.Message);
    }

    /// <summary>A stream that cannot be read, mimicking a broken multipart section.</summary>
    private sealed class WriteOnlyStream : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => 0;

        public override long Position
        {
            get => 0;
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // ----------------------------------------------------------------------- size

    [Fact]
    public async Task FileExactlyAtTheLimit_IsAccepted()
    {
        var bytes = Png(1024);
        var validator = CreateValidator(maxBytes: bytes.Length);

        var (content, _) = await validator.ValidateAndReadAsync(
            Stream(bytes), "photo.png", "image/png", bytes.Length);

        Assert.Equal(bytes.Length, content.Length);
    }

    [Fact]
    public async Task DeclaredLengthAboveTheLimit_IsRejectedBeforeReading()
    {
        var bytes = Png();

        var exception = await Assert.ThrowsAsync<PayloadTooLargeException>(() =>
            CreateValidator().ValidateAndReadAsync(
                Stream(bytes), "big.png", "image/png", MaxBytes + 1));

        Assert.Contains("5 MB", exception.Message);
    }

    [Fact]
    public async Task StreamLongerThanTheLimitWithALyingContentLength_IsStillRejected()
    {
        // A client can lie about Content-Length, so the validator caps the bytes it reads.
        var bytes = Png((int)MaxBytes + 1024);

        await Assert.ThrowsAsync<PayloadTooLargeException>(() =>
            CreateValidator().ValidateAndReadAsync(Stream(bytes), "big.png", "image/png", 1024));
    }

    [Fact]
    public async Task LargeButLegalImage_IsAccepted()
    {
        var bytes = Png(2 * 1024 * 1024);

        var (content, contentType) = await CreateValidator().ValidateAndReadAsync(
            Stream(bytes), "big.png", "image/png", bytes.Length);

        Assert.Equal("image/png", contentType);
        Assert.Equal(bytes.Length, content.Length);
    }
}
