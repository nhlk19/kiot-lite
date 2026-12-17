using KiotLite.Web.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;

namespace KiotLite.Web.Endpoints;

/// <summary>
/// Translates DomainException thrown by Minimal API endpoints into the standard SDD 3.1 JSON error envelope.
/// </summary>
public sealed class DomainExceptionHandler(ILogger<DomainExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is BadHttpRequestException badReq)
        {
            var status = badReq.StatusCode == StatusCodes.Status413PayloadTooLarge
                ? StatusCodes.Status413PayloadTooLarge
                : StatusCodes.Status400BadRequest;
            var msg = status == StatusCodes.Status413PayloadTooLarge
                ? "Tệp tải lên vượt quá dung lượng tối đa cho phép (204 MB)."
                : "Yêu cầu gửi lên không hợp lệ hoặc bị gián đoạn.";

            if (httpContext.Request.Path.StartsWithSegments("/api"))
            {
                httpContext.Response.StatusCode = status;
                await httpContext.Response.WriteAsJsonAsync(
                    new
                    {
                        success = false,
                        error = new { code = DomainErrorCodes.ValidationError, message = msg }
                    },
                    cancellationToken);
                return true;
            }
        }

        if (exception is InvalidDataException)
        {
            if (httpContext.Request.Path.StartsWithSegments("/api"))
            {
                httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                await httpContext.Response.WriteAsJsonAsync(
                    new
                    {
                        success = false,
                        error = new { code = DomainErrorCodes.ValidationError, message = "Dữ liệu tệp gửi lên không hợp lệ hoặc bị hỏng." }
                    },
                    cancellationToken);
                return true;
            }
        }

        if (exception is not DomainException domainEx)
        {
            if (httpContext.Request.Path.StartsWithSegments("/api"))
            {
                logger.LogError(exception, "Unhandled exception on API endpoint {Path}", httpContext.Request.Path);
                httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
                await httpContext.Response.WriteAsJsonAsync(
                    new
                    {
                        success = false,
                        error = new
                        {
                            code = "INTERNAL_ERROR",
                            message = "Đã xảy ra lỗi hệ thống. Vui lòng thử lại."
                        }
                    },
                    cancellationToken);
                return true;
            }

            return false;
        }

        httpContext.Response.StatusCode = domainEx.HttpStatusCode;
        await httpContext.Response.WriteAsJsonAsync(
            new
            {
                success = false,
                error = new
                {
                    code = domainEx.Code,
                    message = domainEx.Message,
                    details = domainEx.Details
                }
            },
            cancellationToken);
        return true;
    }
}
