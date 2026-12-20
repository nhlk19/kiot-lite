using KiotLite.Web.Domain.Common;
using KiotLite.Web.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace KiotLite.Web.Endpoints;

public static class BackupEndpoints
{
    private const long MaxRestoreMultipartBytes = BackupService.MaxRestoreFileBytes + 4L * 1024 * 1024;

    public static IEndpointRouteBuilder MapBackupEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/backup/status", async (BackupService backupService, CancellationToken ct) =>
        {
            var status = await backupService.GetStatusAsync(ct);
            return Results.Ok(new { success = true, data = status });
        }).RequireAuthorization();

        app.MapPost("/api/v1/backup/download", async (
            HttpContext httpContext,
            IAntiforgery antiforgery,
            BackupService backupService,
            CancellationToken ct) =>
        {
            try
            {
                await antiforgery.ValidateRequestAsync(httpContext);
            }
            catch (AntiforgeryValidationException)
            {
                return Results.BadRequest(new
                {
                    success = false,
                    error = new { code = DomainErrorCodes.ValidationError, message = "Hết thời gian đăng nhập. Vui lòng tải lại trang và thử lại." }
                });
            }

            var backup = await backupService.CreateBackupStreamAsync(ct);
            httpContext.Response.RegisterForDisposeAsync(backup);
            return Results.File(backup.Stream, "application/gzip", backup.FileName);
        }).RequireAuthorization();

        app.MapPost("/api/v1/backup/restore", async (
            HttpContext httpContext,
            IAntiforgery antiforgery,
            BackupService backupService,
            CancellationToken ct) =>
        {
            try
            {
                await antiforgery.ValidateRequestAsync(httpContext);
            }
            catch (AntiforgeryValidationException)
            {
                return Results.BadRequest(new
                {
                    success = false,
                    error = new { code = DomainErrorCodes.ValidationError, message = "Hết thời gian đăng nhập. Vui lòng tải lại trang và thử lại." }
                });
            }

            if (!httpContext.Request.HasFormContentType)
            {
                return Results.BadRequest(new
                {
                    success = false,
                    error = new { code = DomainErrorCodes.ValidationError, message = "Yêu cầu gửi tệp chưa đúng định dạng." }
                });
            }

            var form = await httpContext.Request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
            if (file is null || file.Length == 0)
            {
                return Results.BadRequest(new
                {
                    success = false,
                    error = new { code = DomainErrorCodes.ValidationError, message = "Vui lòng chọn tệp sao lưu." }
                });
            }

            if (file.Length > BackupService.MaxRestoreFileBytes)
            {
                return Results.BadRequest(new
                {
                    success = false,
                    error = new { code = DomainErrorCodes.ValidationError, message = "Tệp sao lưu lớn hơn mức cho phép (tối đa 200 MB)." }
                });
            }

            await using var stream = file.OpenReadStream();
            var result = await backupService.RestoreFromStreamAsync(stream, ct);
            return Results.Ok(new { success = true, data = result });
        })
        .RequireAuthorization()
        .WithMetadata(new RequestSizeLimitAttribute(MaxRestoreMultipartBytes))
        .WithMetadata(new RequestFormLimitsAttribute { MultipartBodyLengthLimit = MaxRestoreMultipartBytes });

        return app;
    }
}
