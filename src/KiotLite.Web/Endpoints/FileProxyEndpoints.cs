using KiotLite.Web.Domain.Common;
using KiotLite.Web.Services;
using Minio.Exceptions;

namespace KiotLite.Web.Endpoints;

public static class FileProxyEndpoints
{
    public static IEndpointRouteBuilder MapFileProxyEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/files/{**key}", async (
            string key,
            MediaService mediaService,
            HttpContext httpContext,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (!MediaService.IsSafeObjectKey(key))
            {
                return Results.Json(
                    new
                    {
                        success = false,
                        error = new { code = DomainErrorCodes.ValidationError, message = "Đường dẫn ảnh không hợp lệ." }
                    },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            try
            {
                var bytes = await mediaService.ReadObjectBytesAsync(key, ct);
                var ext = Path.GetExtension(key).ToLowerInvariant();
                var contentType = ext switch
                {
                    ".png" => "image/png",
                    ".jpg" or ".jpeg" => "image/jpeg",
                    _ => "image/webp"
                };
                httpContext.Response.Headers.CacheControl = "private, max-age=86400";
                return Results.File(bytes, contentType);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is ObjectNotFoundException or BucketNotFoundException)
            {
                return Results.NotFound();
            }
            catch (Exception ex)
            {
                loggerFactory.CreateLogger("FileProxy").LogWarning(ex, "MinIO unavailable reading {ObjectKey}", key);
                return Results.Json(
                    new { success = false, error = new { code = "STORAGE_UNAVAILABLE", message = "Không thể tải ảnh từ kho lưu trữ." } },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        }).RequireAuthorization();

        return app;
    }
}
