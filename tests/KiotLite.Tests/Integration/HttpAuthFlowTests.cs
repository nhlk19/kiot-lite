using System.Net;
using System.Text.RegularExpressions;
using KiotLite.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KiotLite.Tests.Integration;

[Collection(nameof(PostgresCollection))]
public sealed class HttpAuthFlowTests(PostgresTestFixture fixture)
{
    [Fact]
    public async Task StaticSsrAuthFlow_VerifiesLoginUi_InvalidAttempt_CookieSignIn_ShellMarkup_AndLogout()
    {
        var tempKeysDir = Path.Combine(Path.GetTempPath(), "kiot-test-keys-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempKeysDir);

        try
        {
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseSetting("ConnectionStrings:DefaultConnection", fixture.ConnectionString);
                    builder.UseSetting("DataProtection:KeysPath", tempKeysDir);
                });

            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = true
            });

            // 1. Health & Static CSS/JS assets succeed
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/css/kiot.css")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/js/kiot-interop.js")).StatusCode);

            // 1b. Unauthenticated /Error and unknown route must not leak MainLayout shell
            var unauthError = await client.GetAsync("/Error");
            var errHtml = await unauthError.Content.ReadAsStringAsync();
            Assert.DoesNotContain("kiot-header", errHtml);
            Assert.DoesNotContain("kiot-bottom-nav", errHtml);

            var unauth404 = await client.GetAsync("/nonexistent-route-404");
            var html404 = await unauth404.Content.ReadAsStringAsync();
            Assert.DoesNotContain("kiot-header", html404);
            Assert.DoesNotContain("kiot-bottom-nav", html404);

            // 1c. POST /auth/login without antiforgery token redirects to /login?err=csrf
            var csrfLogin = await client.PostAsync("/auth/login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["username"] = "admin",
                ["password"] = "123456"
            }));
            Assert.Equal(HttpStatusCode.Redirect, csrfLogin.StatusCode);
            Assert.Contains("err=csrf", csrfLogin.Headers.Location?.ToString() ?? string.Empty);

            // 2. Unauthenticated access to / and /dashboard redirects to /login
            var unauthRoot = await client.GetAsync("/");
            Assert.Equal(HttpStatusCode.Redirect, unauthRoot.StatusCode);
            Assert.Equal("/login", unauthRoot.Headers.Location?.OriginalString);

            var unauthDash = await client.GetAsync("/dashboard");
            Assert.Equal(HttpStatusCode.Redirect, unauthDash.StatusCode);
            Assert.Contains("/login", unauthDash.Headers.Location?.ToString());

            // 3. GET /login renders Static SSR form matching 04_Mockup (without Demo unlock button)
            var loginPage = await client.GetAsync("/login");
            Assert.Equal(HttpStatusCode.OK, loginPage.StatusCode);
            var loginHtml = await loginPage.Content.ReadAsStringAsync();
            Assert.Contains("login-shell", loginHtml);
            Assert.Contains("toggle-pw-btn", loginHtml);
            Assert.DoesNotContain("btn-login-pos", loginHtml);
            Assert.DoesNotContain("Mở khóa (Demo)", loginHtml);

            var loginToken = ExtractAntiforgeryToken(loginHtml);

            // 4. Wrong password redirects with remaining attempts banner
            var badLogin = await client.PostAsync("/auth/login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = loginToken,
                ["username"] = "admin",
                ["password"] = "wrong-pw",
                ["target"] = "/dashboard"
            }));
            Assert.Equal(HttpStatusCode.Redirect, badLogin.StatusCode);
            var badLoc = badLogin.Headers.Location?.ToString() ?? string.Empty;
            Assert.Contains("err=invalid", badLoc);
            Assert.Contains("rem=4", badLoc);

            var loginWithErrHtml = await (await client.GetAsync(badLoc)).Content.ReadAsStringAsync();
            Assert.Contains("4 lần thử", loginWithErrHtml);

            // 5. Valid POST /auth/login sets auth cookie & redirects to /dashboard
            var loginToken2 = ExtractAntiforgeryToken(loginWithErrHtml);
            var postLogin = await client.PostAsync("/auth/login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = loginToken2,
                ["username"] = "admin",
                ["password"] = "123456",
                ["rememberMe"] = "true",
                ["target"] = "/dashboard"
            }));
            Assert.Equal(HttpStatusCode.Redirect, postLogin.StatusCode);
            Assert.Equal("/dashboard", postLogin.Headers.Location?.OriginalString);

            // 6. Authenticated / redirects to /dashboard and /dashboard renders MainLayout shell
            var authRoot = await client.GetAsync("/");
            Assert.Equal(HttpStatusCode.Redirect, authRoot.StatusCode);
            Assert.Equal("/dashboard", authRoot.Headers.Location?.OriginalString);

            var authedDash = await client.GetAsync("/dashboard");
            Assert.Equal(HttpStatusCode.OK, authedDash.StatusCode);
            var dashHtmlRaw = await authedDash.Content.ReadAsStringAsync();
            var dashHtml = WebUtility.HtmlDecode(dashHtmlRaw);
            Assert.Contains("Tổng quan", dashHtml);
            Assert.Contains("Bán hàng", dashHtml);
            Assert.Contains("Kho hàng", dashHtml);
            Assert.Contains("Đối tác", dashHtml);
            Assert.Contains("Sổ quỹ", dashHtml);
            Assert.Contains("Báo cáo", dashHtml);
            Assert.Contains("Cài đặt", dashHtml);
            Assert.Contains("kiot-global-search-input", dashHtml);
            Assert.Contains("kiot-bell-btn", dashHtml);
            Assert.Contains("Chủ cửa hàng", dashHtml);
            Assert.DoesNotContain("kiot-mobile-drawer", dashHtml);
            Assert.Contains("href=\"/menu\"", dashHtml);
            Assert.Contains("kiot-bottom-nav", dashHtml);
            Assert.Contains("components-reconnect-modal", dashHtml);

            // 8. Authenticated access to Phase 1, 2 & 3 screens
            foreach (var path in new[]
                     {
                         "/menu",
                         "/settings",
                         "/products",
                         "/products/create",
                         "/purchases",
                         "/purchases?tab=return",
                         "/inventory/stock-takes",
                         "/pos",
                         "/orders",
                         "/customers",
                         "/suppliers",
                         "/cashbook",
                         "/reports/pnl",
                         "/reports/other",
                         "/notifications",
                         "/settings/guide",
                         "/guide"
                     })
            {
                var pageResp = await client.GetAsync(path);
                if (pageResp.StatusCode != HttpStatusCode.OK)
                {
                    var body = await pageResp.Content.ReadAsStringAsync();
                    Assert.Fail($"GET {path} returned {(int)pageResp.StatusCode}: {body[..Math.Min(1500, body.Length)]}");
                }
            }

            // PDF endpoint returns 404 for nonexistent order when authenticated (not 401/500)
            var pdfMissingResp = await client.GetAsync("/api/v1/sales-orders/999999/pdf?size=A5");
            Assert.Equal(HttpStatusCode.NotFound, pdfMissingResp.StatusCode);

            // Seed a quick completed order and verify PDF download endpoint returns 200 application/pdf
            long pdfOrderId;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var dbFactory = scope.ServiceProvider.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<KiotLite.Web.Data.AppDbContext>>();
                await using var db = await dbFactory.CreateDbContextAsync();
                var prod = new KiotLite.Web.Domain.Entities.Product
                {
                    Sku = "SP-PDF-" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant(),
                    Name = "Sản phẩm In PDF",
                    BaseUomName = "Cái",
                    OnHandQty = 10m,
                    AvgCostPrice = 50000m,
                    IsActive = true
                };
                db.Products.Add(prod);
                await db.SaveChangesAsync();
                var uom = new KiotLite.Web.Domain.Entities.ProductUom { ProductId = prod.Id, UomName = "Cái", Factor = 1m, IsBase = true, AllowSale = true };
                db.ProductUoms.Add(uom);
                await db.SaveChangesAsync();

                var retailCustId = await db.Customers.Where(c => c.Code == "KH-LE").Select(c => c.Id).FirstAsync();
                var cashId = await db.FundAccounts.Where(f => f.AccountType == KiotLite.Web.Domain.Enums.FundAccountTypes.Cash).Select(f => f.Id).FirstAsync();
                var salesSvc = scope.ServiceProvider.GetRequiredService<KiotLite.Web.Services.SalesService>();
                var ordRes = await salesSvc.CompleteAsync(new KiotLite.Web.Services.SaveSalesOrderRequest(
                    null, retailCustId, null, KiotLite.Web.Domain.Enums.DiscountTypes.Amount, 0m, false, false, null, null,
                    [new(prod.Id, uom.Id, 1m, 100000m, true)],
                    [new(cashId, 100000m)]));
                Assert.True(ordRes.Success, ordRes.Error?.Message);
                pdfOrderId = ordRes.Data!.Id;
            }

            var pdfResp = await client.GetAsync($"/api/v1/sales-orders/{pdfOrderId}/pdf?size=A5");
            Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
            Assert.Equal("application/pdf", pdfResp.Content.Headers.ContentType?.MediaType);
            var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
            Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(pdfBytes, 0, 5));

            // Regression: /purchases?tab=return must still render 200 OK after products exist in DB
            var purchasesReturnAfterSeed = await client.GetAsync("/purchases?tab=return");
            Assert.Equal(HttpStatusCode.OK, purchasesReturnAfterSeed.StatusCode);

            // Guide PDF endpoint returns 200 application/pdf
            var guidePdfResp = await client.GetAsync("/api/v1/guide/pdf");
            Assert.Equal(HttpStatusCode.OK, guidePdfResp.StatusCode);
            Assert.Equal("application/pdf", guidePdfResp.Content.Headers.ContentType?.MediaType);
            var guidePdfBytes = await guidePdfResp.Content.ReadAsByteArrayAsync();
            Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(guidePdfBytes, 0, 5));

            // File proxy blocks unsafe path traversal & requires auth
            var traversalResp = await client.GetAsync("/api/files/products/..%2Fsecret.webp");
            Assert.Equal(HttpStatusCode.BadRequest, traversalResp.StatusCode);

            // Phase 5 export & backup status endpoints succeed when authenticated
            foreach (var exportUrl in new[]
                     {
                         "/api/v1/products/export?format=xlsx",
                         "/api/v1/cashbook/export?format=xlsx",
                         "/api/v1/reports/pnl/export?period=month&format=xlsx",
                         "/api/v1/reports/inventory/export?period=month&format=xlsx",
                         "/api/v1/reports/debt-aging/export?partyType=AR&format=xlsx"
                     })
            {
                var expResp = await client.GetAsync(exportUrl);
                Assert.Equal(HttpStatusCode.OK, expResp.StatusCode);
                Assert.Equal(
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    expResp.Content.Headers.ContentType?.MediaType);
            }

            var csvResp = await client.GetAsync("/api/v1/reports/pnl/export?period=month&format=csv");
            Assert.Equal(HttpStatusCode.OK, csvResp.StatusCode);
            var csvBytes = await csvResp.Content.ReadAsByteArrayAsync();
            Assert.True(csvBytes.Length >= 3 && csvBytes[0] == 0xEF && csvBytes[1] == 0xBB && csvBytes[2] == 0xBF);

            var backupStatusResp = await client.GetAsync("/api/v1/backup/status");
            Assert.Equal(HttpStatusCode.OK, backupStatusResp.StatusCode);

            // Malformed date on export returns 400 BadRequest
            var badDateExport = await client.GetAsync("/api/v1/reports/pnl/export?from=not-a-date&format=csv");
            Assert.Equal(HttpStatusCode.BadRequest, badDateExport.StatusCode);

            // POST backup/download and backup/restore without antiforgery token return 400 BadRequest (not 200)
            var csrfBackupDl = await client.PostAsync("/api/v1/backup/download", new FormUrlEncodedContent([]));
            Assert.Equal(HttpStatusCode.BadRequest, csrfBackupDl.StatusCode);

            using var emptyRestoreContent = new MultipartFormDataContent();
            var csrfBackupRestore = await client.PostAsync("/api/v1/backup/restore", emptyRestoreContent);
            Assert.Equal(HttpStatusCode.BadRequest, csrfBackupRestore.StatusCode);

            // POST /auth/logout without antiforgery token redirects to /login?err=csrf (session untouched)
            var csrfLogout = await client.PostAsync("/auth/logout", new FormUrlEncodedContent([]));
            Assert.Equal(HttpStatusCode.Redirect, csrfLogout.StatusCode);
            Assert.Contains("err=csrf", csrfLogout.Headers.Location?.ToString() ?? string.Empty);

            // 9. POST /auth/logout clears cookie and redirects to /login
            var logoutToken = ExtractAntiforgeryToken(dashHtmlRaw);
            var logoutResp = await client.PostAsync("/auth/logout", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = logoutToken
            }));
            Assert.Equal(HttpStatusCode.Redirect, logoutResp.StatusCode);
            Assert.Equal("/login", logoutResp.Headers.Location?.OriginalString);

            var afterLogoutDash = await client.GetAsync("/dashboard");
            Assert.Equal(HttpStatusCode.Redirect, afterLogoutDash.StatusCode);
            Assert.Contains("/login", afterLogoutDash.Headers.Location?.ToString());

            // 8. ReturnUrl query parameter on /login is preserved as hidden target
            var returnUrlHtml = await (await client.GetAsync("/login?ReturnUrl=%2Fpos")).Content.ReadAsStringAsync();
            Assert.Contains(@"id=""login-target-input"" value=""/pos""", returnUrlHtml);
        }
        finally
        {
            if (Directory.Exists(tempKeysDir))
                Directory.Delete(tempKeysDir, recursive: true);
        }
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = Regex.Match(
            html,
            """name="__RequestVerificationToken"[^>]*value="([^"]+)""",
            RegexOptions.IgnoreCase);
        Assert.True(match.Success, "Expected Antiforgery token input in HTML.");
        return match.Groups[1].Value;
    }
}
