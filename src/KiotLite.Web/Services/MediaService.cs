using KiotLite.Web.Domain.Common;
using Minio;
using Minio.DataModel.Args;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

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

    private static readonly HashSet<string> AllowedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg",
        "image/png",
        "image/webp"
    };

    private string BucketName => configuration["Minio:Bucket"] ?? "kiot-lite-images";

    /// <summary>
    /// Validates magic bytes, strips EXIF, auto-orients, and encodes WebP main (<=1200px) & 300x300 thumbnail.
    /// </summary>
    public static async Task<ProcessedImageOutput> ProcessImageAsync(Stream sourceStream, CancellationToken ct = default)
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

        ms.Position = 0;
        SixLabors.ImageSharp.Formats.IImageFormat? format;
        try
        {
            format = await Image.DetectFormatAsync(ms, ct);
        }
        catch (UnknownImageFormatException)
        {
            format = null;
        }

        if (format is null || !AllowedMimeTypes.Contains(format.DefaultMimeType))
        {
            throw new DomainException(
                DomainErrorCodes.ValidationError,
                "Định dạng ảnh không hợp lệ. Chỉ hỗ trợ JPG, PNG hoặc WebP.",
                400);
        }

        ms.Position = 0;
        ImageInfo info;
        try
        {
            info = await Image.IdentifyAsync(ms, ct);
        }
        catch (ImageFormatException)
        {
            throw new DomainException(
                DomainErrorCodes.ValidationError,
                "Tệp ảnh bị hỏng hoặc không đúng định dạng.",
                400);
        }

        if (info.Width <= 0
            || info.Height <= 0
            || info.Width > MaxPixelDimension
            || info.Height > MaxPixelDimension
            || info.Width * (long)info.Height > MaxPixelArea)
        {
            throw new DomainException(DomainErrorCodes.ValidationError, "Kích thước pixel ảnh vượt quá giới hạn cho phép.", 400);
        }

        ms.Position = 0;
        Image image;
        try
        {
            image = await Image.LoadAsync(ms, ct);
        }
        catch (Exception ex) when (ex is ImageFormatException or InvalidImageContentException)
        {
            throw new DomainException(
                DomainErrorCodes.ValidationError,
                "Tệp ảnh bị hỏng hoặc không thể giải mã.",
                400);
        }

        using (image)
        {
            // Must orient BEFORE stripping EXIF Orientation tag
            image.Mutate(x => x.AutoOrient());
            image.Metadata.ExifProfile = null;
            image.Metadata.XmpProfile = null;
            image.Metadata.IptcProfile = null;

            byte[] mainBytes;
            using (var mainClone = image.Clone(ctx =>
            {
                if (ctx.GetCurrentSize().Width > MainMaxDimension || ctx.GetCurrentSize().Height > MainMaxDimension)
                {
                    ctx.Resize(new ResizeOptions
                    {
                        Mode = ResizeMode.Max,
                        Size = new Size(MainMaxDimension, MainMaxDimension)
                    });
                }
            }))
            using (var outMain = new MemoryStream())
            {
                await mainClone.SaveAsWebpAsync(outMain, new WebpEncoder { Quality = 82 }, ct);
                mainBytes = outMain.ToArray();
            }

            byte[] thumbBytes;
            using (var thumbClone = image.Clone(ctx =>
                ctx.Resize(new ResizeOptions
                {
                    Mode = ResizeMode.Crop,
                    Size = new Size(ThumbDimension, ThumbDimension)
                })))
            using (var outThumb = new MemoryStream())
            {
                await thumbClone.SaveAsWebpAsync(outThumb, new WebpEncoder { Quality = 78 }, ct);
                thumbBytes = outThumb.ToArray();
            }

            return new ProcessedImageOutput(mainBytes, thumbBytes);
        }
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
        var processed = await ProcessImageAsync(fileStream, ct);
        var key = $"store/logo_{Guid.NewGuid():N}.webp";

        await EnsureBucketAsync(ct);
        await PutWebpAsync(key, processed.ThumbWebp, ct);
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
