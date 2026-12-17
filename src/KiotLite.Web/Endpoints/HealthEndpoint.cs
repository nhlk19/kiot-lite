using KiotLite.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Web.Endpoints;

public static class HealthEndpoint
{
    public static IEndpointRouteBuilder MapHealthEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health", async (
            IDbContextFactory<AppDbContext> dbFactory,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            try
            {
                await using var db = await dbFactory.CreateDbContextAsync(ct);
                await db.Database.ExecuteSqlRawAsync("SELECT 1", ct);
                return Results.Ok(new { success = true, data = new { status = "Healthy" } });
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                loggerFactory.CreateLogger("HealthCheck").LogError(ex, "Database health check failed.");
                return Results.Json(
                    new
                    {
                        success = false,
                        error = new { code = "UNHEALTHY", message = "Không thể kết nối cơ sở dữ liệu." }
                    },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        }).AllowAnonymous();

        return app;
    }
}
