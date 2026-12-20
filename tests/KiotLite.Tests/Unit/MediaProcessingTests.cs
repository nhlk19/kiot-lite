using System.Text;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Services;
using SkiaSharp;

namespace KiotLite.Tests.Unit;

public sealed class MediaProcessingTests
{
    [Theory]
    [InlineData("products/1/abc.webp", true)]
    [InlineData("products/temp/abc_thumb.webp", true)]
    [InlineData("store/logo_123.webp", true)]
    [InlineData("../secret.webp", false)]
    [InlineData("products/../secret.webp", false)]
    [InlineData("products\\1\\abc.webp", false)]
    [InlineData("products/1/abc\n.webp", false)]
    [InlineData("other/abc.webp", false)]
    [InlineData("products/", false)]
    [InlineData("", false)]
    public void IsSafeObjectKey_EnforcesAllowedPrefixesAndBlocksTraversal(string key, bool expected)
    {
        Assert.Equal(expected, MediaService.IsSafeObjectKey(key));
    }

    [Fact]
    public async Task ProcessImageAsync_AutoOrientsExifBeforeStrippingMetadata()
    {
        // Create a 40x20 JPEG and inject EXIF Orientation=6 (90 deg CW -> visual output must be 20x40)
        byte[] rawJpeg;
        using (var bmp = new SKBitmap(40, 20))
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.Teal);
            using var img = SKImage.FromBitmap(bmp);
            using var data = img.Encode(SKEncodedImageFormat.Jpeg, 90);
            rawJpeg = data.ToArray();
        }

        byte[] app1ExifOrientation6 =
        [
            0xFF, 0xE1, 0x00, 0x22,
            0x45, 0x78, 0x69, 0x66, 0x00, 0x00, // Exif\0\0
            0x4D, 0x4D, 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08, // TIFF BE header
            0x00, 0x01, // 1 IFD entry
            0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, 0x06, 0x00, 0x00, // Orientation = 6
            0x00, 0x00, 0x00, 0x00 // Next IFD = 0
        ];

        var jpegWithExif = new byte[rawJpeg.Length + app1ExifOrientation6.Length];
        Buffer.BlockCopy(rawJpeg, 0, jpegWithExif, 0, 2); // FF D8
        Buffer.BlockCopy(app1ExifOrientation6, 0, jpegWithExif, 2, app1ExifOrientation6.Length);
        Buffer.BlockCopy(rawJpeg, 2, jpegWithExif, 2 + app1ExifOrientation6.Length, rawJpeg.Length - 2);

        using var jpegStream = new MemoryStream(jpegWithExif);
        var output = await MediaService.ProcessImageAsync(jpegStream);

        Assert.Equal("WEBP", Encoding.ASCII.GetString(output.MainWebp, 8, 4));

        using var outData = SKData.CreateCopy(output.MainWebp);
        using var outCodec = SKCodec.Create(outData);
        Assert.NotNull(outCodec);
        Assert.Equal(SKEncodedImageFormat.Webp, outCodec.EncodedFormat);
        Assert.Equal(20, outCodec.Info.Width);
        Assert.Equal(40, outCodec.Info.Height);
        Assert.Equal(SKEncodedOrigin.TopLeft, outCodec.EncodedOrigin);
        Assert.DoesNotContain("EXIF", Encoding.ASCII.GetString(output.MainWebp));
        Assert.DoesNotContain("XMP ", Encoding.ASCII.GetString(output.MainWebp));
    }

    [Fact]
    public async Task ProcessLogoAsync_PreservesAspectRatioWithoutSquareCropping()
    {
        byte[] widePng;
        using (var bmp = new SKBitmap(400, 100))
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.Navy);
            using var img = SKImage.FromBitmap(bmp);
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            widePng = data.ToArray();
        }

        using var ms = new MemoryStream(widePng);
        var logoWebp = await MediaService.ProcessLogoAsync(ms);

        using var outData = SKData.CreateCopy(logoWebp);
        using var outCodec = SKCodec.Create(outData);
        Assert.NotNull(outCodec);
        Assert.Equal(SKEncodedImageFormat.Webp, outCodec.EncodedFormat);
        Assert.Equal(400, outCodec.Info.Width);
        Assert.Equal(100, outCodec.Info.Height);
    }

    [Fact]
    public async Task ProcessImageAsync_CorruptOrDisallowedPayload_ThrowsValidationDomainException()
    {
        // PNG header followed by garbage bytes
        var corruptPng = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0xFF, 0xEE };
        using var ms = new MemoryStream(corruptPng);

        var ex = await Assert.ThrowsAsync<DomainException>(() => MediaService.ProcessImageAsync(ms));
        Assert.Equal(DomainErrorCodes.ValidationError, ex.Code);
    }
}
