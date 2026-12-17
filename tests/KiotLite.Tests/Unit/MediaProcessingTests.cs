using System.Text;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Services;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.PixelFormats;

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
        // Create a 40x20 JPEG with EXIF Orientation=6 (90 deg CW -> visual output must be 20x40)
        using var jpegStream = new MemoryStream();
        using (var img = new Image<Rgba32>(40, 20))
        {
            img.Metadata.ExifProfile = new ExifProfile();
            img.Metadata.ExifProfile.SetValue(ExifTag.Orientation, (ushort)6);
            await img.SaveAsJpegAsync(jpegStream);
        }

        jpegStream.Position = 0;
        var output = await MediaService.ProcessImageAsync(jpegStream);

        Assert.Equal("WEBP", Encoding.ASCII.GetString(output.MainWebp, 8, 4));

        using var outMs = new MemoryStream(output.MainWebp);
        using var decoded = await Image.LoadAsync(outMs);
        Assert.Equal(20, decoded.Width);
        Assert.Equal(40, decoded.Height);
        Assert.Null(decoded.Metadata.ExifProfile);
        Assert.Null(decoded.Metadata.XmpProfile);
        Assert.Null(decoded.Metadata.IptcProfile);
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
