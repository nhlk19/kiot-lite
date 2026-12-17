using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Text.Json;
using KiotLite.Web.Domain.Common;
using Microsoft.Extensions.Logging;
using Minio;
using Minio.DataModel.Args;
using Npgsql;

namespace KiotLite.Web.Services;

public sealed record BackupStatusDto(
    DateTimeOffset? LastBackupAt,
    string? LastBackupFileName,
    long LastBackupSizeBytes,
    int LastBackupMinioObjects,
    bool PgToolsAvailable,
    string? PgToolsMessage);

public sealed record GeneratedBackupResult(byte[] Bytes, string FileName);

public sealed record BackupRestoreResultDto(
    int MinioObjectsRestored,
    string DatabaseName,
    string Message);

internal sealed record BackupManifest(
    DateTimeOffset CreatedAt,
    string DatabaseName,
    bool MinioIncluded,
    int MinioObjectCount,
    string AppVersion);

public sealed class BackupService(
    IConfiguration configuration,
    IMinioClient minioClient,
    IWebHostEnvironment env,
    ILogger<BackupService> logger)
{
    public const long MaxRestoreFileBytes = 200L * 1024 * 1024;
    public const long MaxDecompressedExtractBytes = 2L * 1024 * 1024 * 1024;
    public const int MaxArchiveEntries = 50_000;
    private static readonly TimeSpan PgToolTimeout = TimeSpan.FromMinutes(5);
    private static readonly SemaphoreSlim OperationLock = new(1, 1);
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private string BucketName => configuration["Minio:Bucket"] ?? "kiot-lite-images";

    private string BackupDirectory
    {
        get
        {
            var configured = configuration["Backup:Directory"];
            var path = string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(env.ContentRootPath, "backups")
                : Path.IsPathRooted(configured)
                    ? configured
                    : Path.Combine(env.ContentRootPath, configured);
            Directory.CreateDirectory(path);
            return path;
        }
    }

    private string MetadataFilePath => Path.Combine(BackupDirectory, "last-backup.json");

    public async Task<BackupStatusDto> GetStatusAsync(CancellationToken ct = default)
    {
        var pgDump = FindPgBinary("pg_dump");
        var pgRestore = FindPgBinary("pg_restore");
        var toolsOk = pgDump is not null && pgRestore is not null;
        var toolsMsg = toolsOk
            ? null
            : "Không tìm thấy pg_dump / pg_restore trên máy chủ (kiểm tra PATH hoặc cấu hình Backup:PgBinDir).";

        if (!File.Exists(MetadataFilePath))
            return new BackupStatusDto(null, null, 0, 0, toolsOk, toolsMsg);

        try
        {
            await using var fs = File.OpenRead(MetadataFilePath);
            var meta = await JsonSerializer.DeserializeAsync<BackupStatusMetadata>(fs, JsonOpts, ct);
            if (meta is null)
                return new BackupStatusDto(null, null, 0, 0, toolsOk, toolsMsg);

            return new BackupStatusDto(
                meta.CreatedAt,
                meta.FileName,
                meta.SizeBytes,
                meta.MinioObjectCount,
                toolsOk,
                toolsMsg);
        }
        catch
        {
            return new BackupStatusDto(null, null, 0, 0, toolsOk, toolsMsg);
        }
    }

    public async Task<GeneratedBackupResult> CreateBackupAsync(CancellationToken ct = default)
    {
        if (!await OperationLock.WaitAsync(0, ct))
        {
            throw new DomainException(
                DomainErrorCodes.Conflict,
                "Đang có tiến trình sao lưu hoặc khôi phục khác chạy. Vui lòng chờ hoàn tất rồi thử lại.",
                409);
        }

        try
        {
            var pgDump = FindPgBinary("pg_dump")
                ?? throw new DomainException(
                    DomainErrorCodes.Conflict,
                    "Không tìm thấy công cụ pg_dump để sao lưu PostgreSQL.",
                    500);

            var connStr = configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");
            var csb = new NpgsqlConnectionStringBuilder(connStr);

            var tempDir = Path.Combine(Path.GetTempPath(), $"kiot-backup-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var dumpPath = Path.Combine(tempDir, "database.dump");
                var args = new List<string>
                {
                    "-Fc",
                    "--no-owner",
                    "--no-privileges",
                    "-h", csb.Host ?? "127.0.0.1",
                    "-p", csb.Port.ToString(),
                    "-U", csb.Username ?? "kiot",
                    "-d", csb.Database ?? "kiot_lite",
                    "-f", dumpPath
                };

                await RunPgToolAsync(pgDump, args, csb.Password, logger, ct);

                var minioDir = Path.Combine(tempDir, "minio");
                Directory.CreateDirectory(minioDir);
                var minioObjects = await DownloadMinioObjectsAsync(minioDir, ct);

                var stamp = VietnamClock.NowVietnam.ToString("yyyyMMdd_HHmmss");
                var archiveName = $"kiot-backup-{stamp}.tar.gz";
                var manifest = new BackupManifest(
                    VietnamClock.UtcNow,
                    csb.Database ?? "kiot_lite",
                    minioObjects.MinioIncluded,
                    minioObjects.Count,
                    "kiot-lite-v1");

                var manifestPath = Path.Combine(tempDir, "manifest.json");
                await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest, JsonOpts), ct);

                var archivePath = Path.Combine(tempDir, archiveName);
                await using (var outFs = File.Create(archivePath))
                await using (var gzip = new GZipStream(outFs, CompressionLevel.Optimal, leaveOpen: true))
                await using (var tar = new TarWriter(gzip, TarEntryFormat.Pax, leaveOpen: true))
                {
                    await tar.WriteEntryAsync(manifestPath, "manifest.json", ct);
                    await tar.WriteEntryAsync(dumpPath, "database.dump", ct);

                    foreach (var (relKey, localPath) in minioObjects.Files)
                    {
                        await tar.WriteEntryAsync(localPath, $"minio/{relKey}", ct);
                    }
                }

                var bytes = await File.ReadAllBytesAsync(archivePath, ct);
                var savedMeta = new BackupStatusMetadata(VietnamClock.UtcNow, archiveName, bytes.Length, minioObjects.Count);
                await SaveMetadataAtomicallyAsync(savedMeta, ct);

                return new GeneratedBackupResult(bytes, archiveName);
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }
        finally
        {
            OperationLock.Release();
        }
    }

    public async Task<BackupRestoreResultDto> RestoreFromStreamAsync(Stream archiveStream, CancellationToken ct = default)
    {
        if (!await OperationLock.WaitAsync(0, ct))
        {
            throw new DomainException(
                DomainErrorCodes.Conflict,
                "Đang có tiến trình sao lưu hoặc khôi phục khác chạy. Vui lòng chờ hoàn tất rồi thử lại.",
                409);
        }

        try
        {
            var pgRestore = FindPgBinary("pg_restore")
                ?? throw new DomainException(
                    DomainErrorCodes.Conflict,
                    "Không tìm thấy công cụ pg_restore để khôi phục PostgreSQL.",
                    500);

            var connStr = configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");
            var csb = new NpgsqlConnectionStringBuilder(connStr);

            var tempDir = Path.Combine(Path.GetTempPath(), $"kiot-restore-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var archiveFilePath = Path.Combine(tempDir, "upload.tar.gz");
                await CopyBoundedToFileAsync(archiveStream, archiveFilePath, MaxRestoreFileBytes, ct);

                await using (var readFs = File.OpenRead(archiveFilePath))
                {
                    await ExtractArchiveSafeAsync(readFs, tempDir, ct);
                }

                var dumpPath = Path.Combine(tempDir, "database.dump");
                if (!File.Exists(dumpPath))
                {
                    throw new DomainException(
                        DomainErrorCodes.ValidationError,
                        "Tệp sao lưu không hợp lệ: thiếu database.dump.",
                        400);
                }

                await ValidatePgCustomDumpHeaderAsync(dumpPath, ct);

                NpgsqlConnection.ClearAllPools();

                var args = new List<string>
                {
                    "--clean",
                    "--if-exists",
                    "--no-owner",
                    "--no-privileges",
                    "--exit-on-error",
                    "-h", csb.Host ?? "127.0.0.1",
                    "-p", csb.Port.ToString(),
                    "-U", csb.Username ?? "kiot",
                    "-d", csb.Database ?? "kiot_lite",
                    dumpPath
                };

                await RunPgToolAsync(pgRestore, args, csb.Password, logger, ct);
                NpgsqlConnection.ClearAllPools();

                var restoredMinio = 0;
                var minioDir = Path.Combine(tempDir, "minio");
                if (Directory.Exists(minioDir))
                {
                    try
                    {
                        restoredMinio = await UploadRestoredMinioAsync(minioDir, ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        logger.LogError(ex, "Database restored, but MinIO upload failed during restore.");
                        throw new DomainException(
                            DomainErrorCodes.Conflict,
                            "Đã khôi phục cơ sở dữ liệu nhưng tải ảnh lên MinIO gặp sự cố. Kiểm tra kết nối MinIO.",
                            500);
                    }
                }

                return new BackupRestoreResultDto(
                    restoredMinio,
                    csb.Database ?? "kiot_lite",
                    $"Đã khôi phục toàn bộ cơ sở dữ liệu ({csb.Database}) và {restoredMinio} tệp ảnh MinIO.");
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }
        finally
        {
            OperationLock.Release();
        }
    }

    public static async Task ExtractArchiveSafeAsync(Stream archiveStream, string extractRoot, CancellationToken ct = default)
    {
        try
        {
            await using var gzip = new GZipStream(archiveStream, CompressionMode.Decompress, leaveOpen: true);
            await using var reader = new TarReader(gzip, leaveOpen: true);

            long totalExtractedBytes = 0;
            var entryCount = 0;
            TarEntry? entry;
            while ((entry = await reader.GetNextEntryAsync(copyData: false, ct)) is not null)
            {
                if (++entryCount > MaxArchiveEntries)
                {
                    throw new DomainException(
                        DomainErrorCodes.ValidationError,
                        "Gói sao lưu chứa quá nhiều mục không hợp lệ.",
                        400);
                }

                if (entry.EntryType is TarEntryType.SymbolicLink or TarEntryType.HardLink)
                {
                    throw new DomainException(
                        DomainErrorCodes.ValidationError,
                        $"Gói sao lưu chứa liên kết không an toàn ({entry.Name}).",
                        400);
                }

                if (entry.EntryType is TarEntryType.Directory
                    or TarEntryType.GlobalExtendedAttributes
                    or TarEntryType.ExtendedAttributes)
                {
                    continue;
                }

                if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                {
                    throw new DomainException(
                        DomainErrorCodes.ValidationError,
                        $"Gói sao lưu chứa loại mục không được phép ({entry.EntryType}: {entry.Name}).",
                        400);
                }

                if (entry.Length < 0 || totalExtractedBytes + entry.Length > MaxDecompressedExtractBytes)
                {
                    throw new DomainException(
                        DomainErrorCodes.ValidationError,
                        "Dung lượng giải nén gói sao lưu vượt quá giới hạn an toàn.",
                        400);
                }

                var targetPath = ValidateArchiveEntryPath(entry.Name, extractRoot);
                var targetParent = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(targetParent))
                    Directory.CreateDirectory(targetParent);

                await entry.ExtractToFileAsync(targetPath, overwrite: true, ct);
                totalExtractedBytes += new FileInfo(targetPath).Length;
                if (totalExtractedBytes > MaxDecompressedExtractBytes)
                {
                    throw new DomainException(
                        DomainErrorCodes.ValidationError,
                        "Dung lượng giải nén gói sao lưu vượt quá giới hạn an toàn.",
                        400);
                }
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            throw new DomainException(
                DomainErrorCodes.ValidationError,
                "Tệp sao lưu .tar.gz bị hỏng hoặc không đúng định dạng.",
                400);
        }
    }

    private async Task SaveMetadataAtomicallyAsync(BackupStatusMetadata savedMeta, CancellationToken ct)
    {
        var tempMeta = Path.Combine(BackupDirectory, $"last-backup.{Guid.NewGuid():N}.tmp");
        await File.WriteAllTextAsync(tempMeta, JsonSerializer.Serialize(savedMeta, JsonOpts), ct);
        File.Move(tempMeta, MetadataFilePath, overwrite: true);
    }

    private static async Task CopyBoundedToFileAsync(
        Stream source,
        string destinationPath,
        long maxBytes,
        CancellationToken ct)
    {
        long total = 0;
        var buffer = new byte[81920];
        await using var outFs = File.Create(destinationPath);
        while (true)
        {
            var read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), ct);
            if (read == 0)
                break;

            total += read;
            if (total > maxBytes)
            {
                throw new DomainException(DomainErrorCodes.ValidationError, "Tệp sao lưu vượt quá 200 MB.", 400);
            }

            await outFs.WriteAsync(buffer.AsMemory(0, read), ct);
        }

        if (total == 0)
            throw new DomainException(DomainErrorCodes.ValidationError, "Tệp sao lưu trống.", 400);
    }

    private static async Task ValidatePgCustomDumpHeaderAsync(string dumpPath, CancellationToken ct)
    {
        var header = new byte[5];
        await using var fs = File.OpenRead(dumpPath);
        var read = await fs.ReadAsync(header.AsMemory(0, 5), ct);
        if (read < 5 || header[0] != (byte)'P' || header[1] != (byte)'G' || header[2] != (byte)'D' || header[3] != (byte)'M' || header[4] != (byte)'P')
        {
            throw new DomainException(
                DomainErrorCodes.ValidationError,
                "Tệp database.dump không đúng định dạng PostgreSQL Custom (-Fc).",
                400);
        }
    }

    /// <summary>
    /// Strict Tar-Slip / path-traversal guard for archive entries.
    /// Rejects rooted paths, drive letters, backslashes, null bytes, '..', and escapes outside extractRoot.
    /// Leading/inline '.' segments (e.g. './database.dump' produced by tar -C dir .) are normalized safely.
    /// </summary>
    public static string ValidateArchiveEntryPath(string entryName, string extractRoot)
    {
        if (string.IsNullOrWhiteSpace(entryName) || entryName.IndexOf('\0') >= 0)
            throw new DomainException(DomainErrorCodes.ValidationError, "Tên tệp trong gói sao lưu không hợp lệ.", 400);

        if (entryName.StartsWith('/') || entryName.StartsWith('\\') || entryName.Contains('\\') || entryName.Contains(':'))
            throw new DomainException(DomainErrorCodes.ValidationError, $"Đường dẫn tệp trong gói sao lưu không an toàn: {entryName}", 400);

        var rawSegments = entryName.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (rawSegments.Any(s => s == ".."))
            throw new DomainException(DomainErrorCodes.ValidationError, $"Phát hiện đường dẫn vượt cấp không hợp lệ: {entryName}", 400);

        var segments = rawSegments.Where(s => s != ".").ToArray();
        if (segments.Length == 0)
            throw new DomainException(DomainErrorCodes.ValidationError, $"Đường dẫn tệp trong gói sao lưu không hợp lệ: {entryName}", 400);

        var rootFull = Path.GetFullPath(extractRoot);
        if (!rootFull.EndsWith(Path.DirectorySeparatorChar))
            rootFull += Path.DirectorySeparatorChar;

        var combined = Path.GetFullPath(Path.Combine([rootFull, .. segments]));
        if (!combined.StartsWith(rootFull, StringComparison.Ordinal))
            throw new DomainException(DomainErrorCodes.ValidationError, $"Đường dẫn giải nén nằm ngoài vùng cho phép: {entryName}", 400);

        return combined;
    }

    private async Task<(bool MinioIncluded, int Count, List<(string RelKey, string LocalPath)> Files)> DownloadMinioObjectsAsync(
        string minioDir,
        CancellationToken ct)
    {
        var files = new List<(string RelKey, string LocalPath)>();
        try
        {
            var exists = await minioClient.BucketExistsAsync(new BucketExistsArgs().WithBucket(BucketName), ct);
            if (!exists)
                return (true, 0, files);

            var listArgs = new ListObjectsArgs().WithBucket(BucketName).WithRecursive(true);
            await foreach (var item in minioClient.ListObjectsEnumAsync(listArgs, ct))
            {
                if (item.IsDir || string.IsNullOrWhiteSpace(item.Key))
                    continue;
                if (!MediaService.IsSafeObjectKey(item.Key))
                    continue;

                var localPath = ValidateArchiveEntryPath(item.Key, minioDir);
                var parent = Path.GetDirectoryName(localPath);
                if (!string.IsNullOrEmpty(parent))
                    Directory.CreateDirectory(parent);

                await using var outFs = File.Create(localPath);
                await minioClient.GetObjectAsync(
                    new GetObjectArgs()
                        .WithBucket(BucketName)
                        .WithObject(item.Key)
                        .WithCallbackStream(stream => stream.CopyTo(outFs)),
                    ct);

                files.Add((item.Key, localPath));
            }

            return (true, files.Count, files);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "MinIO unavailable during backup; proceeding with PostgreSQL dump only.");
            return (false, 0, files);
        }
    }

    private async Task<int> UploadRestoredMinioAsync(string minioDir, CancellationToken ct)
    {
        var exists = await minioClient.BucketExistsAsync(new BucketExistsArgs().WithBucket(BucketName), ct);
        if (!exists)
            await minioClient.MakeBucketAsync(new MakeBucketArgs().WithBucket(BucketName), ct);

        var count = 0;
        foreach (var filePath in Directory.EnumerateFiles(minioDir, "*", SearchOption.AllDirectories))
        {
            var relKey = Path.GetRelativePath(minioDir, filePath).Replace('\\', '/');
            if (!MediaService.IsSafeObjectKey(relKey))
                continue;

            var ext = Path.GetExtension(relKey).ToLowerInvariant();
            var contentType = ext switch
            {
                ".webp" => "image/webp",
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                _ => "application/octet-stream"
            };

            var bytes = await File.ReadAllBytesAsync(filePath, ct);
            using var ms = new MemoryStream(bytes);
            await minioClient.PutObjectAsync(
                new PutObjectArgs()
                    .WithBucket(BucketName)
                    .WithObject(relKey)
                    .WithStreamData(ms)
                    .WithObjectSize(bytes.Length)
                    .WithContentType(contentType),
                ct);
            count++;
        }

        return count;
    }

    private string? FindPgBinary(string baseName)
    {
        var exeName = OperatingSystem.IsWindows() ? $"{baseName}.exe" : baseName;
        var configuredDir = configuration["Backup:PgBinDir"];
        if (!string.IsNullOrWhiteSpace(configuredDir))
        {
            var p = Path.Combine(configuredDir, exeName);
            if (File.Exists(p)) return p;
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir.Trim(), exeName);
            if (File.Exists(candidate)) return candidate;
        }

        if (OperatingSystem.IsWindows())
        {
            const string pgRoot = @"C:\Program Files\PostgreSQL";
            if (Directory.Exists(pgRoot))
            {
                var found = Directory.GetDirectories(pgRoot)
                    .OrderByDescending(d => d)
                    .Select(d => Path.Combine(d, "bin", exeName))
                    .FirstOrDefault(File.Exists);
                if (found is not null) return found;
            }
        }
        else
        {
            foreach (var dir in new[] { "/usr/bin", "/usr/local/bin" })
            {
                var p = Path.Combine(dir, exeName);
                if (File.Exists(p)) return p;
            }
        }

        return null;
    }

    private static async Task RunPgToolAsync(
        string exePath,
        IReadOnlyList<string> args,
        string? password,
        ILogger<BackupService> logger,
        CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        if (!string.IsNullOrEmpty(password))
            psi.Environment["PGPASSWORD"] = password;

        foreach (var a in args)
            psi.ArgumentList.Add(a);

        using var proc = Process.Start(psi)
            ?? throw new DomainException(DomainErrorCodes.Conflict, $"Không thể khởi chạy {Path.GetFileName(exePath)}.", 500);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(PgToolTimeout);
        var linkedCt = timeoutCts.Token;

        var stdoutTask = proc.StandardOutput.ReadToEndAsync(linkedCt);
        var stderrTask = proc.StandardError.ReadToEndAsync(linkedCt);
        try
        {
            await proc.WaitForExitAsync(linkedCt);
        }
        catch (OperationCanceledException)
        {
            try { proc.Kill(entireProcessTree: true); } catch { /* ignore cleanup failure */ }
            if (ct.IsCancellationRequested)
                throw;

            throw new DomainException(
                DomainErrorCodes.Conflict,
                $"Tiến trình {Path.GetFileName(exePath)} quá thời gian cho phép (5 phút). Vui lòng thử lại khi hệ thống ít bận.",
                500);
        }

        var stderr = await stderrTask;
        _ = await stdoutTask;

        if (proc.ExitCode != 0)
        {
            logger.LogError("{Tool} exited with code {ExitCode}: {Stderr}", Path.GetFileName(exePath), proc.ExitCode, stderr);
            throw new DomainException(
                DomainErrorCodes.Conflict,
                $"Thao tác {Path.GetFileName(exePath)} thất bại (mã {proc.ExitCode}). Kiểm tra tệp sao lưu hoặc kết nối PostgreSQL.",
                500);
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Ignore temp cleanup failures
        }
    }

    private sealed record BackupStatusMetadata(
        DateTimeOffset CreatedAt,
        string FileName,
        long SizeBytes,
        int MinioObjectCount);
}
