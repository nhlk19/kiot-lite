using KiotLite.Web.Data;
using KiotLite.Web.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace KiotLite.Web.Services;

public sealed record AuthenticatedUserDto(long Id, string Username, string DisplayName, string? Phone);

public sealed record AuthLockoutInfo(bool IsLocked, DateTimeOffset? LockedUntil, int RemainingAttempts);

public sealed record AuthAttemptResult(
    bool Success,
    AuthenticatedUserDto? User,
    string? ErrorCode,
    string? ErrorMessage,
    int RemainingAttempts,
    DateTimeOffset? LockedUntil);

public sealed record ShellContextDto(string StoreName, string AdminDisplayName, string AdminUsername);

public sealed class AuthService(IDbContextFactory<AppDbContext> dbFactory)
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public async Task<AuthAttemptResult> AuthenticateAsync(
        string? username,
        string? password,
        CancellationToken ct = default)
    {
        var trimmedUser = username?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmedUser) || string.IsNullOrEmpty(password))
        {
            return new AuthAttemptResult(
                false,
                null,
                DomainErrorCodes.ValidationError,
                "Vui lòng nhập đầy đủ Tên đăng nhập và Mật khẩu.",
                MaxFailedAttempts,
                null);
        }

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Username == trimmedUser, ct);
        var now = VietnamClock.UtcNow;

        if (user is null)
        {
            return new AuthAttemptResult(
                false,
                null,
                DomainErrorCodes.Unauthorized,
                "Tên đăng nhập hoặc mật khẩu không đúng.",
                MaxFailedAttempts,
                null);
        }

        if (user.LockedUntil.HasValue && user.LockedUntil.Value > now)
        {
            return new AuthAttemptResult(
                false,
                null,
                DomainErrorCodes.AccountLocked,
                "Tài khoản bị khóa tạm thời do nhập sai 5 lần liên tiếp.",
                0,
                user.LockedUntil.Value);
        }

        // Clear expired lockout before verifying password
        if (user.LockedUntil.HasValue && user.LockedUntil.Value <= now)
        {
            user.FailedAttempts = 0;
            user.LockedUntil = null;
        }

        // Must use BCrypt.Verify (never EnhancedVerify) for pgcrypto $2a$10$ compatibility
        var isValid = BCrypt.Net.BCrypt.Verify(password, user.PasswordHash);
        if (!isValid)
        {
            user.FailedAttempts = (short)Math.Min(short.MaxValue, user.FailedAttempts + 1);
            if (user.FailedAttempts >= MaxFailedAttempts)
            {
                user.LockedUntil = now.Add(LockoutDuration);
                await db.SaveChangesAsync(ct);

                return new AuthAttemptResult(
                    false,
                    null,
                    DomainErrorCodes.AccountLocked,
                    "Tài khoản bị khóa tạm thời do nhập sai 5 lần liên tiếp.",
                    0,
                    user.LockedUntil);
            }

            await db.SaveChangesAsync(ct);
            var remaining = Math.Max(0, MaxFailedAttempts - user.FailedAttempts);
            return new AuthAttemptResult(
                false,
                null,
                DomainErrorCodes.Unauthorized,
                $"Tên đăng nhập hoặc mật khẩu không đúng. Còn {remaining} lần thử trước khi khóa 15 phút.",
                remaining,
                null);
        }

        user.FailedAttempts = 0;
        user.LockedUntil = null;
        user.LastLoginAt = now;
        await db.SaveChangesAsync(ct);

        return new AuthAttemptResult(
            true,
            new AuthenticatedUserDto(user.Id, user.Username, user.DisplayName, user.Phone),
            null,
            null,
            MaxFailedAttempts,
            null);
    }

    public async Task<AuthLockoutInfo> GetLockoutStateAsync(string? username = null, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var target = string.IsNullOrWhiteSpace(username) ? "admin" : username.Trim();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Username == target, ct);
        if (user is null)
            return new AuthLockoutInfo(false, null, MaxFailedAttempts);

        var now = VietnamClock.UtcNow;
        if (user.LockedUntil.HasValue && user.LockedUntil.Value > now)
            return new AuthLockoutInfo(true, user.LockedUntil.Value, 0);

        var remaining = user.LockedUntil.HasValue ? MaxFailedAttempts : Math.Max(0, MaxFailedAttempts - user.FailedAttempts);
        return new AuthLockoutInfo(false, null, remaining);
    }

    public async Task<string> GetStoreNameAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var storeName = await db.StoreSettings
            .AsNoTracking()
            .Where(s => s.Id == 1)
            .Select(s => s.StoreName)
            .FirstOrDefaultAsync(ct);
        return string.IsNullOrWhiteSpace(storeName) ? "Cửa hàng Kiot-Lite" : storeName;
    }

    public async Task<ShellContextDto> GetShellContextAsync(string? username, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var storeName = await db.StoreSettings
            .AsNoTracking()
            .Where(s => s.Id == 1)
            .Select(s => s.StoreName)
            .FirstOrDefaultAsync(ct) ?? "Cửa hàng Kiot-Lite";

        if (string.IsNullOrWhiteSpace(username))
            return new ShellContextDto(storeName, "Chủ cửa hàng", "admin");

        var user = await db.Users
            .AsNoTracking()
            .Where(u => u.Username == username.Trim())
            .Select(u => new { u.DisplayName, u.Username })
            .FirstOrDefaultAsync(ct);

        return new ShellContextDto(
            storeName,
            user?.DisplayName ?? "Chủ cửa hàng",
            user?.Username ?? "admin");
    }

    public async Task<AuthenticatedUserDto?> GetProfileAsync(long userId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new AuthenticatedUserDto(u.Id, u.Username, u.DisplayName, u.Phone))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<DomainResult<AuthenticatedUserDto>> UpdateProfileAsync(
        long userId,
        string displayName,
        string? phone,
        CancellationToken ct = default)
    {
        var cleanName = displayName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
            return DomainResult<AuthenticatedUserDto>.Fail(DomainErrorCodes.ValidationError, "Tên hiển thị không được để trống.");
        if (cleanName.Length > 100)
            return DomainResult<AuthenticatedUserDto>.Fail(DomainErrorCodes.ValidationError, "Tên hiển thị tối đa 100 ký tự.");

        var cleanPhone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        if (cleanPhone is { Length: > 30 })
            return DomainResult<AuthenticatedUserDto>.Fail(DomainErrorCodes.ValidationError, "Số điện thoại tối đa 30 ký tự.");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return DomainResult<AuthenticatedUserDto>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy tài khoản quản trị.");

        user.DisplayName = cleanName;
        user.Phone = cleanPhone;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            return DbExceptionMapper.FailResult<AuthenticatedUserDto>(ex);
        }

        return DomainResult<AuthenticatedUserDto>.Ok(
            new AuthenticatedUserDto(user.Id, user.Username, user.DisplayName, user.Phone));
    }

    public async Task<DomainResult<bool>> ChangePasswordAsync(
        long userId,
        string currentPassword,
        string newPassword,
        CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(currentPassword) || string.IsNullOrWhiteSpace(newPassword))
            return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Vui lòng nhập đầy đủ mật khẩu hiện tại và mật khẩu mới.");

        if (newPassword.Length < 6)
            return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Mật khẩu mới phải có ít nhất 6 ký tự.");

        if (System.Text.Encoding.UTF8.GetByteCount(newPassword) > 72)
            return DomainResult<bool>.Fail(DomainErrorCodes.ValidationError, "Mật khẩu mới vượt quá 72 byte cho phép.");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return DomainResult<bool>.Fail(DomainErrorCodes.NotFound, "Không tìm thấy tài khoản quản trị.");

        if (!BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash))
            return DomainResult<bool>.Fail(DomainErrorCodes.Unauthorized, "Mật khẩu hiện tại không đúng.");

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword, workFactor: 10);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            return DbExceptionMapper.FailResult<bool>(ex);
        }

        return DomainResult<bool>.Ok(true);
    }
}
