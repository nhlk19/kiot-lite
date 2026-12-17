using System.Security.Claims;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace KiotLite.Web.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/auth/login", async (
            HttpContext httpContext,
            IAntiforgery antiforgery,
            AuthService authService,
            CancellationToken ct) =>
        {
            if (!httpContext.Request.HasFormContentType)
                return Results.Redirect("/login?err=empty");

            try
            {
                await antiforgery.ValidateRequestAsync(httpContext);
            }
            catch (AntiforgeryValidationException)
            {
                return Results.Redirect("/login?err=csrf");
            }

            var form = await httpContext.Request.ReadFormAsync(ct);
            var username = form["username"].ToString();
            var password = form["password"].ToString();
            var rememberRaw = form["rememberMe"].ToString();
            var rememberMe = string.Equals(rememberRaw, "true", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(rememberRaw, "on", StringComparison.OrdinalIgnoreCase);

            var targetRaw = form["target"].ToString();
            var redirectUrl = ResolveSafeRedirect(targetRaw);

            var result = await authService.AuthenticateAsync(username, password, ct);
            if (!result.Success || result.User is null)
            {
                var trimmed = username.Trim();
                if (trimmed.Length > 100)
                    trimmed = trimmed[..100];
                var safeUser = Uri.EscapeDataString(trimmed);
                if (result.ErrorCode == DomainErrorCodes.AccountLocked && result.LockedUntil.HasValue)
                {
                    return Results.Redirect($"/login?err=locked&u={safeUser}");
                }

                if (result.ErrorCode == DomainErrorCodes.ValidationError)
                {
                    return Results.Redirect($"/login?err=empty&u={safeUser}");
                }

                return Results.Redirect($"/login?err=invalid&rem={result.RemainingAttempts}&u={safeUser}");
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, result.User.Id.ToString()),
                new(ClaimTypes.Name, result.User.Username),
                new("display_name", result.User.DisplayName),
                new(ClaimTypes.Role, "VT-01")
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);
            var props = new AuthenticationProperties
            {
                IsPersistent = rememberMe,
                AllowRefresh = true,
                ExpiresUtc = rememberMe ? DateTimeOffset.UtcNow.AddDays(30) : null
            };

            await httpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                props);

            return Results.Redirect(redirectUrl);
        })
        .AllowAnonymous()
        .RequireRateLimiting("login");

        app.MapPost("/auth/logout", async (
            HttpContext httpContext,
            IAntiforgery antiforgery) =>
        {
            try
            {
                await antiforgery.ValidateRequestAsync(httpContext);
            }
            catch (AntiforgeryValidationException)
            {
                return Results.Redirect("/login?err=csrf");
            }

            await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Redirect("/login");
        })
        .RequireAuthorization();

        return app;
    }

    private static string ResolveSafeRedirect(string? rawTarget)
    {
        if (string.Equals(rawTarget, "pos", StringComparison.OrdinalIgnoreCase)
            || string.Equals(rawTarget, "/pos", StringComparison.OrdinalIgnoreCase))
        {
            return "/pos";
        }

        if (!string.IsNullOrWhiteSpace(rawTarget)
            && !rawTarget.Any(char.IsControl)
            && rawTarget.StartsWith('/')
            && !rawTarget.StartsWith("//")
            && !rawTarget.StartsWith("/\\"))
        {
            return rawTarget;
        }

        return "/dashboard";
    }
}
