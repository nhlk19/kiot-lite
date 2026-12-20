using KiotLite.Web.Domain.Common;
using Minio;
using Minio.DataModel.Args;
using SkiaSharp;

namespace KiotLite.Web.Services;

public sealed record ProcessedImageOutput(byte[] MainWebp, byte[] ThumbWebp);

public sealed record UploadedMediaKeys(string ObjectKey, string ThumbnailKey);

public sealed class MediaService(IMinioClient minioClient, IConfiguration configuration)
{
    public const int MaxFileSizeBytes = 5 * 1024 * 1024;
    private const int MaxPixelDimension = 10000;
    private const long MaxPixelArea = 25_000_000L;
    private const int MainMaxDimension = 1200;
    private const int ThumbDimension = 300;
    private const int LogoMaxDimension = 400;

    private string BucketName => configuration["Minio:Bucket"] ?? "kiot-lite-images";

    /// <summary>
    /// Validates magic bytes, strips EXIF, auto-orients, and encodes WebP main (<=1200px) & 300x300 thumbnail.
    /// </summary>
    public static async Task<ProcessedImageOutput> ProcessImageAsync(Stream sourceStream, CancellationToken ct = default)
    {
        using var oriented = await DecodeAndOrientBitmapAsync(sourceStream, ct);

        using var mainBitmap = ResizeFit(oriented, MainMaxDimension);
        var mainBytes = EncodeWebp(mainBitmap, 82);

        using var thumbBitmap = ResizeCenterCropSquare(oriented, ThumbDimension);
        var thumbBytes = EncodeWebp(thumbBitmap, 78);

        return new ProcessedImageOutput(mainBytes, thumbBytes);
    }

    /// <summary>
    /// Validates, strips EXIF, auto-orients, and resizes a store logo preserving aspect ratio (<=400px).
    /// </summary>
    public static async Task<byte[]> ProcessLogoAsync(Stream sourceStream, CancellationToken ct = default)
    {
        using var oriented = await DecodeAndOrientBitmapAsync(sourceStream, ct);
        using var logoBitmap = ResizeFit(oriented, LogoMaxDimension);
        return EncodeWebp(logoBitmap, 85);
    }

    private static async Task<SKBitmap> DecodeAndOrientBitmapAsync(Stream sourceStream, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        long totalRead = 0;
        while (true)
        {
            var read = await sourceStream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct);
            if (read == 0)
                break;

            totalRead += read;
            if (totalRead > MaxFileSizeBytes)
                throw new DomainException(DomainErrorCodes.ValidationError, "Ảnh vượt quá giới hạn 5 MB.", 400);

            await ms.WriteAsync(buffer.AsMemory(0, read), ct);
        }

        if (ms.Length == 0)
            throw new DomainException(DomainErrorCodes.ValidationError, "Tệp ảnh trống.", 400);

        using var skData = SKData.CreateCopy(ms.ToArray());
        using var codec = SKCodec.Create(skData);
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp))
        {
            throw new DomainException(
                DomainErrorCodes.ValidationError,
                "Ảnh không đúng định dạng cho phép.",
                400);
        }

        var info = codec.Info;
        if (info.Width <= 0
            || info.Height <= 0
            || info.Width > MaxPixelDimension
            || info.Height > MaxPixelDimension
            || info.Width * (long)info.Height > MaxPixelArea)
        {
            throw new DomainException(DomainErrorCodes.ValidationError, "Ảnh có độ phân giải quá lớn.", 400);
        }

        var alphaType = info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul;
        var decodeInfo = new SKImageInfo(info.Width, info.Height, SKColorType.Bgra8888, alphaType);
        var rawBitmap = new SKBitmap(decodeInfo);
        var codecResult = codec.GetPixels(decodeInfo, rawBitmap.GetPixels());
        if (codecResult != SKCodecResult.Success)
        {
            rawBitmap.Dispose();
            throw new DomainException(
                DomainErrorCodes.ValidationError,
                "Tệp ảnh bị hỏng hoặc không đọc được.",
                400);
        }

        var origin = codec.EncodedOrigin;
        if (origin == SKEncodedOrigin.TopLeft || origin == SKEncodedOrigin.Default)
            return rawBitmap;

        try
        {
            return ApplyExifOrientation(rawBitmap, origin);
        }
        finally
        {
            rawBitmap.Dispose();
        }
    }

    private static SKBitmap ApplyExifOrientation(SKBitmap source, SKEncodedOrigin origin)
    {
        var w = source.Width;
        var h = source.Height;
        var swapAxes = origin is SKEncodedOrigin.LeftTop
            or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom
            or SKEncodedOrigin.LeftBottom;

        var targetInfo = new SKImageInfo(swapAxes ? h : w, swapAxes ? w : h, source.ColorType, source.AlphaType);
        var oriented = new SKBitmap(targetInfo);
        using var canvas = new SKCanvas(oriented);
        canvas.Clear(SKColors.Transparent);

        switch (origin)
        {
            case SKEncodedOrigin.TopRight:
                canvas.Translate(w, 0);
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.BottomRight:
                canvas.Translate(w, h);
                canvas.RotateDegrees(180);
                break;
            case SKEncodedOrigin.BottomLeft:
                canvas.Translate(0, h);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.LeftTop:
                canvas.Scale(-1, 1);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(h, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom:
                canvas.Translate(h, w);
                canvas.Scale(1, -1);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, w);
                canvas.RotateDegrees(270);
                break;
        }

        canvas.DrawBitmap(source, 0, 0);
        canvas.Flush();
        return oriented;
    }

    private static SKBitmap ResizeFit(SKBitmap source, int maxDimension)
    {
        if (source.Width <= maxDimension && source.Height <= maxDimension)
            return source.Copy();

        var scale = Math.Min((double)maxDimension / source.Width, (double)maxDimension / source.Height);
        var targetW = Math.Max(1, (int)Math.Round(source.Width * scale, MidpointRounding.AwayFromZero));
        var targetH = Math.Max(1, (int)Math.Round(source.Height * scale, MidpointRounding.AwayFromZero));

        var resized = source.Resize(new SKImageInfo(targetW, targetH, source.ColorType, source.AlphaType), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return resized ?? source.Copy();
    }

    private static SKBitmap ResizeCenterCropSquare(SKBitmap source, int targetSize)
    {
        var side = Math.Min(source.Width, source.Height);
        var cropX = (source.Width - side) / 2f;
        var cropY = (source.Height - side) / 2f;
        var srcRect = new SKRect(cropX, cropY, cropX + side, cropY + side);
        var dstRect = new SKRect(0, 0, targetSize, targetSize);

        var target = new SKBitmap(new SKImageInfo(targetSize, targetSize, source.ColorType, source.AlphaType));
        using var canvas = new SKCanvas(target);
        canvas.Clear(SKColors.Transparent);
        using var image = SKImage.FromBitmap(source);
        using var paint = new SKPaint { IsAntialias = true };
        canvas.DrawImage(image, srcRect, dstRect, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
        canvas.Flush();
        return target;
    }

    private static byte[] EncodeWebp(SKBitmap bitmap, int quality)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Webp, quality)
            ?? throw new DomainException(DomainErrorCodes.ValidationError, "Không thể nén ảnh WebP.", 500);
        return encoded.ToArray();
    }

    public async Task<UploadedMediaKeys> UploadProductImageAsync(long productId, Stream fileStream, CancellationToken ct = default)
    {
        var processed = await ProcessImageAsync(fileStream, ct);
        var id = Guid.NewGuid().ToString("N");
        var prefix = productId > 0 ? $"products/{productId}" : "products/temp";
        var objectKey = $"{prefix}/{id}.webp";
        var thumbKey = $"{prefix}/{id}_thumb.webp";

        await EnsureBucketAsync(ct);
        await PutWebpAsync(objectKey, processed.MainWebp, ct);
        try
        {
            await PutWebpAsync(thumbKey, processed.ThumbWebp, ct);
        }
        catch
        {
            await RemoveObjectQuietlyAsync(objectKey, CancellationToken.None);
            throw;
        }

        return new UploadedMediaKeys(objectKey, thumbKey);
    }

    public async Task<string> UploadStoreLogoAsync(Stream fileStream, CancellationToken ct = default)
    {
        var logoBytes = await ProcessLogoAsync(fileStream, ct);
        var key = $"store/logo_{Guid.NewGuid():N}.webp";

        await EnsureBucketAsync(ct);
        await PutWebpAsync(key, logoBytes, ct);
        return key;
    }

    public async Task<byte[]> ReadObjectBytesAsync(string key, CancellationToken ct = default)
    {
        if (!IsSafeObjectKey(key))
            throw new DomainException(DomainErrorCodes.ValidationError, "Đường dẫn tệp không hợp lệ.", 400);

        using var ms = new MemoryStream();
        await minioClient.GetObjectAsync(
            new GetObjectArgs()
                .WithBucket(BucketName)
                .WithObject(key)
                .WithCallbackStream(stream => stream.CopyTo(ms)),
            ct);
        return ms.ToArray();
    }

    public async Task RemoveObjectQuietlyAsync(string? key, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(key) || !IsSafeObjectKey(key))
            return;

        try
        {
            await minioClient.RemoveObjectAsync(
                new RemoveObjectArgs().WithBucket(BucketName).WithObject(key),
                ct);
        }
        catch
        {
            // Ignore missing object or transient storage cleanup errors after DB removal
        }
    }

    public static bool IsSafeObjectKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return false;

        if (key.Contains("..") || key.Contains('\\') || key.Contains(':') || key.StartsWith('/') || key.Any(char.IsControl))
            return false;

        if (key.StartsWith("products/", StringComparison.Ordinal))
            return key.Length > "products/".Length;

        if (key.StartsWith("store/", StringComparison.Ordinal))
            return key.Length > "store/".Length;

        return false;
    }

    private async Task EnsureBucketAsync(CancellationToken ct)
    {
        var exists = await minioClient.BucketExistsAsync(
            new BucketExistsArgs().WithBucket(BucketName),
            ct);
        if (!exists)
        {
            await minioClient.MakeBucketAsync(
                new MakeBucketArgs().WithBucket(BucketName),
                ct);
        }
    }

    private async Task PutWebpAsync(string objectKey, byte[] data, CancellationToken ct)
    {
        using var ms = new MemoryStream(data);
        await minioClient.PutObjectAsync(
            new PutObjectArgs()
                .WithBucket(BucketName)
                .WithObject(objectKey)
                .WithStreamData(ms)
                .WithObjectSize(data.Length)
                .WithContentType("image/webp"),
            ct);
    }
}
