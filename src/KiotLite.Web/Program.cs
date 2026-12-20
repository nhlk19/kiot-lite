using System.Threading.RateLimiting;
using FluentValidation;
using KiotLite.Web.Components;
using KiotLite.Web.Data;
using KiotLite.Web.Endpoints;
using KiotLite.Web.Services;
using KiotLite.Web.Validators;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Minio;
using QuestPDF.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// 1. Third-party library startup initialization
QuestPDF.Settings.License = LicenseType.Community;
if (OperatingSystem.IsLinux())
{
    ClosedXML.Excel.LoadOptions.DefaultGraphicEngine =
        new ClosedXML.Graphics.DefaultGraphicEngine("DejaVu Sans");
}

// 2. Database (IDbContextFactory only — never inject Scoped AppDbContext into Blazor components)
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Missing ConnectionStrings:DefaultConnection.");

builder.Services.AddDbContextFactory<AppDbContext>(options =>
{
    options.UseNpgsql(connectionString);
});

// 3. DataProtection Keys + Cookie Auth + ForwardedHeaders
var rawKeysPath = builder.Configuration["DataProtection:KeysPath"] ?? "/app/keys";
var resolvedKeysPath = Path.IsPathRooted(rawKeysPath)
    ? rawKeysPath
    : Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, rawKeysPath));
Directory.CreateDirectory(resolvedKeysPath);

builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(resolvedKeysPath))
    .SetApplicationName("kiot-lite");

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/login";
        options.Cookie.Name = ".KiotLite.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromDays(30);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

// 4. Rate limiting for login POST (partitioned per client IP)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            }));
    options.OnRejected = async (context, token) =>
    {
        if (context.HttpContext.Request.Path.StartsWithSegments("/auth/login"))
        {
            context.HttpContext.Response.Redirect("/login?err=ratelimit");
            return;
        }

        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context.HttpContext.Response.WriteAsJsonAsync(
            new { success = false, error = new { code = "RATE_LIMITED", message = "Thao tác quá nhanh. Vui lòng thử lại sau 1 phút." } },
            token);
    };
});

// 5. Blazor Web App (.NET 8 InteractiveServer + Static SSR Auth)
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options =>
    {
        options.DisconnectedCircuitRetentionPeriod = TimeSpan.FromMinutes(10);
        options.DisconnectedCircuitMaxRetained = 20;
    });

// 6. Domain Services, MinIO, Validators & Error Handling
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddSingleton<IMinioClient>(sp =>
{
    var cfg = sp.GetRequiredService<IConfiguration>();
    var endpoint = cfg["Minio:Endpoint"] ?? "localhost:9000";
    var accessKey = cfg["Minio:AccessKey"];
    var secretKey = cfg["Minio:SecretKey"];
    var useSsl = cfg.GetValue<bool>("Minio:UseSsl");

    if (string.IsNullOrWhiteSpace(accessKey) || string.IsNullOrWhiteSpace(secretKey))
    {
        if (!builder.Environment.IsDevelopment())
            throw new InvalidOperationException("Missing Minio:AccessKey or Minio:SecretKey configuration.");

        accessKey ??= string.Empty;
        secretKey ??= string.Empty;
    }

    var clientBuilder = new MinioClient()
        .WithEndpoint(endpoint)
        .WithCredentials(accessKey, secretKey);

    if (useSsl)
        clientBuilder = clientBuilder.WithSSL();

    return clientBuilder.Build();
});

builder.Services.AddScoped<ShellStateNotifier>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<MediaService>();
builder.Services.AddScoped<PricingService>();
builder.Services.AddScoped<InventoryService>();
builder.Services.AddScoped<PurchasingService>();
builder.Services.AddScoped<ReturnService>();
builder.Services.AddScoped<StockTakeService>();
builder.Services.AddScoped<SalesService>();
builder.Services.AddScoped<PrintExportService>();
builder.Services.AddScoped<DebtService>();
builder.Services.AddScoped<CashbookService>();
builder.Services.AddScoped<AlertService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<BackupService>();
builder.Services.AddScoped<IValidator<SaveProductRequest>, SaveProductValidator>();
builder.Services.AddScoped<IValidator<SavePurchaseOrderRequest>, SavePurchaseOrderValidator>();
builder.Services.AddScoped<IValidator<CompletePurchaseReturnRequest>, CompletePurchaseReturnValidator>();
builder.Services.AddScoped<IValidator<SaveStockTakeRequest>, SaveStockTakeValidator>();
builder.Services.AddScoped<IValidator<SaveSalesOrderRequest>, SaveSalesOrderValidator>();
builder.Services.AddScoped<IValidator<QuickCreateCustomerRequest>, QuickCreateCustomerValidator>();
builder.Services.AddScoped<IValidator<CompleteSalesReturnRequest>, CompleteSalesReturnValidator>();
builder.Services.AddScoped<IValidator<SaveCustomerRequest>, SaveCustomerValidator>();
builder.Services.AddScoped<IValidator<CollectCustomerDebtRequest>, CollectCustomerDebtValidator>();
builder.Services.AddScoped<IValidator<SaveSupplierRequest>, SaveSupplierValidator>();
builder.Services.AddScoped<IValidator<PaySupplierDebtRequest>, PaySupplierDebtValidator>();
builder.Services.AddScoped<IValidator<CreateCashVoucherRequest>, CreateCashVoucherValidator>();
builder.Services.AddScoped<IValidator<CashTransferRequest>, CashTransferValidator>();

var app = builder.Build();

var isRunBackup = args.Contains("--run-backup", StringComparer.OrdinalIgnoreCase);
if (isRunBackup)
{
    using var scope = app.Services.CreateScope();
    var backupSvc = scope.ServiceProvider.GetRequiredService<BackupService>();
    var diskRes = await backupSvc.CreateAndSaveBackupToDiskWithDetailsAsync();
    if (!diskRes.MinioIncluded)
        Console.WriteLine("BACKUP_WARNING=MINIO_UNAVAILABLE");
    Console.WriteLine($"BACKUP_FILE={diskRes.FilePath}");
    return;
}

// 7. SQL-First Migrations via DbUp
if (!app.Configuration.GetValue<bool>("SkipDbMigration"))
{
    var migrationsPath = DbMigrationRunner.ResolveMigrationsPath(app.Environment.ContentRootPath);
    DbMigrationRunner.EnsureMigrated(connectionString, migrationsPath);

    if (app.Environment.IsDevelopment()
        && args.Contains("--clear-demo", StringComparer.OrdinalIgnoreCase))
    {
        using var scope = app.Services.CreateScope();
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
        var mediaSvc = scope.ServiceProvider.GetRequiredService<MediaService>();
        await DevDemoSeeder.ClearDemoAndResetCleanAsync(dbFactory, mediaSvc);
        app.Logger.LogInformation("DevDemoSeeder: Đã xóa sạch dữ liệu test và đưa hệ thống về trạng thái Go-live sạch.");
        return;
    }

    if (app.Environment.IsDevelopment()
        && (args.Contains("--seed-demo", StringComparer.OrdinalIgnoreCase)
            || args.Contains("--seed-demo-only", StringComparer.OrdinalIgnoreCase)
            || app.Configuration.GetValue<bool>("SeedDemo")))
    {
        using var scope = app.Services.CreateScope();
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
        var mediaSvc = scope.ServiceProvider.GetRequiredService<MediaService>();
        var seeded = await DevDemoSeeder.SeedAsync(dbFactory, mediaSvc);
        app.Logger.LogInformation(seeded
            ? "DevDemoSeeder: Đã nạp dữ liệu mẫu thực tế (kèm ảnh MinIO) cho môi trường Development."
            : "DevDemoSeeder: Dữ liệu mẫu đã tồn tại (đã đồng bộ ảnh nếu thiếu).");

        if (args.Contains("--seed-demo-only", StringComparer.OrdinalIgnoreCase))
            return;
    }
}

// 8. Middleware pipeline (ForwardedHeaders MUST precede Auth & Antiforgery)
app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
else
{
    app.UseExceptionHandler();
}

app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// 9. Endpoints & Blazor Root
app.MapHealthEndpoint();
app.MapAuthEndpoints();
app.MapFileProxyEndpoints();
app.MapExportEndpoints();
app.MapBackupEndpoints();
app.MapGet("/", (HttpContext httpContext) =>
    Results.Redirect(httpContext.User.Identity?.IsAuthenticated == true ? "/dashboard" : "/login"))
    .AllowAnonymous();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

public partial class Program { }
