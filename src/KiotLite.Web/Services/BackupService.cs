using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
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
    string? PgToolsMessage,
    bool LastBackupMinioIncluded = true);

public sealed record GeneratedBackupResult(byte[] Bytes, string FileName);

public sealed record GeneratedBackupStreamResult(
    Stream Stream,
    string FileName,
    bool MinioIncluded,
    int MinioObjectCount) : IAsyncDisposable, IDisposable
{
    public void Dispose() => Stream.Dispose();
    public ValueTask DisposeAsync() => Stream.DisposeAsync();
}

public sealed record BackupDiskResult(string FilePath, bool MinioIncluded, int MinioObjectCount);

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
            : "Chức năng sao lưu trên máy chưa sẵn sàng. Vui lòng liên hệ kỹ thuật để bật công cụ sao lưu.";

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
                toolsMsg,
                meta.MinioIncluded ?? true);
        }
        catch
        {
            return new BackupStatusDto(null, null, 0, 0, toolsOk, toolsMsg);
        }
    }

    public async Task<GeneratedBackupResult> CreateBackupAsync(CancellationToken ct = default)
    {
        await using var streamRes = await CreateBackupStreamAsync(ct);
        using var ms = new MemoryStream();
        await streamRes.Stream.CopyToAsync(ms, ct);
        return new GeneratedBackupResult(ms.ToArray(), streamRes.FileName);
    }

    public async Task<GeneratedBackupStreamResult> CreateBackupStreamAsync(CancellationToken ct = default)
    {
        using var opLock = await AcquireExclusiveLockAsync(
            "Đang có người khác sao lưu hoặc phục hồi dữ liệu. Vui lòng chờ xong rồi thử lại.",
            ct);

        var archive = await CreateBackupArchiveToTempAsync(ct);
        try
        {
            var fs = new FileStream(
                archive.ArchivePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 81920,
                useAsync: true);
            var cleanupStream = new TempDirectoryCleanupStream(fs, archive.TempDir);
            return new GeneratedBackupStreamResult(cleanupStream, archive.ArchiveName, archive.MinioIncluded, archive.MinioObjectCount);
        }
        catch
        {
            TryDeleteDirectory(archive.TempDir);
            throw;
        }
    }

    /// <summary>
    /// Creates a full backup archive and writes it into <see cref="BackupDirectory"/> for automated CLI backups.
    /// </summary>
    public async Task<BackupDiskResult> CreateAndSaveBackupToDiskWithDetailsAsync(CancellationToken ct = default)
    {
        using var opLock = await AcquireExclusiveLockAsync(
            "Đang có người khác sao lưu hoặc phục hồi dữ liệu. Vui lòng chờ xong rồi thử lại.",
            ct);

        var archive = await CreateBackupArchiveToTempAsync(ct);
        try
        {
            var destinationPath = Path.Combine(BackupDirectory, archive.ArchiveName);
            File.Copy(archive.ArchivePath, destinationPath, overwrite: true);
            return new BackupDiskResult(destinationPath, archive.MinioIncluded, archive.MinioObjectCount);
        }
        finally
        {
            TryDeleteDirectory(archive.TempDir);
        }
    }

    public async Task<string> CreateAndSaveBackupToDiskAsync(CancellationToken ct = default)
    {
        var result = await CreateAndSaveBackupToDiskWithDetailsAsync(ct);
        return result.FilePath;
    }

    private sealed record TempBackupArchive(
        string TempDir,
        string ArchivePath,
        string ArchiveName,
        long SizeBytes,
        bool MinioIncluded,
        int MinioObjectCount);

    private async Task<TempBackupArchive> CreateBackupArchiveToTempAsync(CancellationToken ct)
    {
        var pgDump = FindPgBinary("pg_dump")
            ?? throw new DomainException(
                DomainErrorCodes.Conflict,
                "Chức năng tạo bản sao lưu trên máy chưa sẵn sàng.",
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

            var archiveSizeBytes = new FileInfo(archivePath).Length;
            var savedMeta = new BackupStatusMetadata(
                VietnamClock.UtcNow,
                archiveName,
                archiveSizeBytes,
                minioObjects.Count,
                minioObjects.MinioIncluded);
            await SaveMetadataAtomicallyAsync(savedMeta, ct);

            return new TempBackupArchive(
                tempDir,
                archivePath,
                archiveName,
                archiveSizeBytes,
                minioObjects.MinioIncluded,
                minioObjects.Count);
        }
        catch
        {
            TryDeleteDirectory(tempDir);
            throw;
        }
    }

    public async Task<BackupRestoreResultDto> RestoreFromStreamAsync(Stream archiveStream, CancellationToken ct = default)
    {
        using var opLock = await AcquireExclusiveLockAsync(
            "Đang có thao tác sao lưu hoặc phục hồi khác chạy. Vui lòng chờ xong rồi thử lại.",
            ct);

        var pgRestore = FindPgBinary("pg_restore")
            ?? throw new DomainException(
                DomainErrorCodes.Conflict,
                "Chức năng phục hồi dữ liệu trên máy chưa sẵn sàng.",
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
                    "Tệp sao lưu không hợp lệ hoặc bị thiếu dữ liệu.",
                    400);
            }

            await ValidatePgCustomDumpHeaderAsync(dumpPath, ct);

            BackupManifest? manifest = null;
            var manifestPath = Path.Combine(tempDir, "manifest.json");
            if (File.Exists(manifestPath))
            {
                try
                {
                    await using var mf = File.OpenRead(manifestPath);
                    manifest = await JsonSerializer.DeserializeAsync<BackupManifest>(mf, JsonOpts, ct);
                }
                catch
                {
                    manifest = null;
                }
            }

            NpgsqlConnection.ClearAllPools();
            await TerminateOtherDatabaseConnectionsAsync(csb, logger, ct);

            var (_, rawToc, tocErr) = await RunPgToolCaptureAsync(
                pgRestore,
                ["--list", dumpPath],
                csb.Password,
                ct);
            if (string.IsNullOrWhiteSpace(rawToc))
            {
                logger.LogError("pg_restore --list produced empty TOC: {Stderr}", tocErr);
                throw new DomainException(
                    DomainErrorCodes.ValidationError,
                    "Tệp sao lưu bị hỏng hoặc không đọc được danh mục dữ liệu.",
                    400);
            }

            var filteredToc = FilterRestoreTocLines(rawToc);
            var tocPath = Path.Combine(tempDir, "toc.list");
            await File.WriteAllTextAsync(tocPath, filteredToc, ct);

            var clientMajor = await GetPgToolMajorVersionAsync(pgRestore, ct);
            var serverMajor = await GetServerMajorVersionAsync(csb, ct);

            string? safetyDumpPath = null;
            var pgDump = FindPgBinary("pg_dump");
            if (pgDump is not null)
            {
                var candidateSafety = Path.Combine(tempDir, "safety.dump");
                var safetyRes = await RunPgToolCaptureAsync(
                    pgDump,
                    [
                        "-Fc",
                        "--no-owner",
                        "--no-privileges",
                        "-h", csb.Host ?? "127.0.0.1",
                        "-p", csb.Port.ToString(),
                        "-U", csb.Username ?? "kiot",
                        "-d", csb.Database ?? "kiot_lite",
                        "-f", candidateSafety
                    ],
                    csb.Password,
                    ct);
                if (safetyRes.ExitCode == 0 && File.Exists(candidateSafety))
                {
                    safetyDumpPath = candidateSafety;
                }
            }

            var restoreOk = await TryRestoreDumpAsync(
                pgRestore,
                csb,
                dumpPath,
                tocPath,
                clientMajor,
                serverMajor,
                logger,
                ct);

            if (!restoreOk || !await VerifyRestoredDatabaseAsync(csb, ct))
            {
                if (safetyDumpPath is not null)
                {
                    try
                    {
                        var (_, safetyRawToc, _) = await RunPgToolCaptureAsync(
                            pgRestore,
                            ["--list", safetyDumpPath],
                            csb.Password,
                            CancellationToken.None);
                        if (!string.IsNullOrWhiteSpace(safetyRawToc))
                        {
                            var safetyTocPath = Path.Combine(tempDir, "safety-toc.list");
                            await File.WriteAllTextAsync(safetyTocPath, FilterRestoreTocLines(safetyRawToc), CancellationToken.None);
                            await TryRestoreDumpAsync(
                                pgRestore,
                                csb,
                                safetyDumpPath,
                                safetyTocPath,
                                clientMajor,
                                serverMajor,
                                logger,
                                CancellationToken.None);
                        }
                    }
                    catch (Exception rollbackEx)
                    {
                        logger.LogError(rollbackEx, "Automatic rollback from pre-restore snapshot failed.");
                    }
                }

                NpgsqlConnection.ClearAllPools();
                throw new DomainException(
                    DomainErrorCodes.Conflict,
                    "Thao tác phục hồi không thành công. Dữ liệu cũ đã được giữ nguyên (nếu có thể phục hồi tự động). Vui lòng kiểm tra tệp sao lưu.",
                    500);
            }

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
                        "Đã phục hồi dữ liệu bán hàng nhưng khôi phục ảnh gặp sự cố. Vui lòng kiểm tra lại kho ảnh.",
                        500);
                }
            }

            var message = manifest is { MinioIncluded: false }
                ? "Đã phục hồi dữ liệu bán hàng (lưu ý: gói sao lưu này được tạo lúc kho ảnh chưa sẵn sàng nên không kèm ảnh sản phẩm)."
                : $"Đã phục hồi toàn bộ dữ liệu và {restoredMinio} ảnh sản phẩm.";

            return new BackupRestoreResultDto(
                restoredMinio,
                csb.Database ?? "kiot_lite",
                message);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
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
                        "Tệp sao lưu chứa nội dung không an toàn.",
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
                        "Tệp sao lưu chứa mục không đúng định dạng.",
                        400);
                }

                if (entry.Length < 0 || totalExtractedBytes + entry.Length > MaxDecompressedExtractBytes)
                {
                    throw new DomainException(
                        DomainErrorCodes.ValidationError,
                        "Dung lượng tệp sao lưu quá giới hạn an toàn.",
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
                        "Dung lượng tệp sao lưu quá giới hạn an toàn.",
                        400);
                }
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            throw new DomainException(
                DomainErrorCodes.ValidationError,
                "Tệp sao lưu bị hỏng hoặc không đúng định dạng.",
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
                "Tệp dữ liệu bên trong gói sao lưu không đúng định dạng.",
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
            ?? throw new DomainException(DomainErrorCodes.Conflict, "Không thể khởi chạy chức năng sao lưu/phục hồi.", 500);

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
                "Thao tác sao lưu/phục hồi mất quá nhiều thời gian. Vui lòng thử lại sau.",
                500);
        }

        var stderr = await stderrTask;
        _ = await stdoutTask;

        if (proc.ExitCode != 0)
        {
            logger.LogError("{Tool} exited with code {ExitCode}: {Stderr}", Path.GetFileName(exePath), proc.ExitCode, stderr);
            throw new DomainException(
                DomainErrorCodes.Conflict,
                "Thao tác sao lưu/phục hồi không thành công. Vui lòng kiểm tra lại tệp sao lưu hoặc kết nối dữ liệu.",
                500);
        }
    }

    internal static string FilterRestoreTocLines(string rawToc)
    {
        if (string.IsNullOrWhiteSpace(rawToc))
            return string.Empty;

        var lines = rawToc.Replace("\r\n", "\n").Split('\n');
        var kept = new List<string>(lines.Length);
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith(';'))
                continue;

            if (Regex.IsMatch(trimmed, @"^\d+;\s+\d+\s+\d+\s+(?:COMMENT\s+-\s+EXTENSION\b|SCHEMA\s+-\s+public\b)", RegexOptions.CultureInvariant))
                continue;

            kept.Add(trimmed);
        }

        return string.Join(Environment.NewLine, kept) + Environment.NewLine;
    }

    internal static bool IsOnlyToleratedCrossVersionRestoreError(string stderr, int clientMajorVersion, int serverMajorVersion)
    {
        if (clientMajorVersion < 17 || serverMajorVersion <= 0 || serverMajorVersion >= 17)
            return false;

        if (string.IsNullOrWhiteSpace(stderr))
            return false;

        var toleratedErrors = 0;
        var lines = stderr.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var line in lines)
        {
            if (line.StartsWith("pg_restore: error:", StringComparison.OrdinalIgnoreCase))
            {
                if (!line.Contains("unrecognized configuration parameter \"transaction_timeout\"", StringComparison.OrdinalIgnoreCase))
                    return false;
                toleratedErrors++;
                continue;
            }

            if (line.StartsWith("Command was:", StringComparison.OrdinalIgnoreCase))
            {
                if (!line.Contains("SET transaction_timeout", StringComparison.OrdinalIgnoreCase))
                    return false;
                continue;
            }

            if (line.StartsWith("pg_restore: warning: errors ignored on restore:", StringComparison.OrdinalIgnoreCase))
            {
                var tail = line["pg_restore: warning: errors ignored on restore:".Length..].Trim();
                if (!int.TryParse(tail, out var reportedCount) || reportedCount != toleratedErrors)
                    return false;
                continue;
            }

            if (line.Contains("ERROR:", StringComparison.OrdinalIgnoreCase)
                || line.Contains("FATAL:", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return toleratedErrors > 0;
    }

    private static async Task<(int ExitCode, string Stdout, string Stderr)> RunPgToolCaptureAsync(
        string exePath,
        IReadOnlyList<string> args,
        string? password,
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
            ?? throw new DomainException(DomainErrorCodes.Conflict, "Không thể khởi chạy chức năng sao lưu/phục hồi.", 500);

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
                "Thao tác sao lưu/phục hồi mất quá nhiều thời gian. Vui lòng thử lại sau.",
                500);
        }

        return (proc.ExitCode, await stdoutTask, await stderrTask);
    }

    private static async Task<int> GetPgToolMajorVersionAsync(string exePath, CancellationToken ct)
    {
        try
        {
            var res = await RunPgToolCaptureAsync(exePath, ["--version"], null, ct);
            var m = Regex.Match(res.Stdout, @"(\d+)(?:\.\d+)?");
            return m.Success && int.TryParse(m.Groups[1].Value, out var major) ? major : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static async Task<int> GetServerMajorVersionAsync(NpgsqlConnectionStringBuilder csb, CancellationToken ct)
    {
        try
        {
            var probeCsb = new NpgsqlConnectionStringBuilder(csb.ConnectionString) { Pooling = false };
            await using var conn = new NpgsqlConnection(probeCsb.ConnectionString);
            await conn.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand("SELECT current_setting('server_version_num')::int / 10000;", conn);
            var scalar = await cmd.ExecuteScalarAsync(ct);
            return scalar is int v ? v : Convert.ToInt32(scalar);
        }
        catch
        {
            return 0;
        }
    }

    private static async Task ResetPublicSchemaAsync(NpgsqlConnectionStringBuilder csb, CancellationToken ct)
    {
        var resetCsb = new NpgsqlConnectionStringBuilder(csb.ConnectionString) { Pooling = false };
        await using var conn = new NpgsqlConnection(resetCsb.ConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "DROP SCHEMA IF EXISTS public CASCADE; CREATE SCHEMA public; GRANT ALL ON SCHEMA public TO CURRENT_USER; GRANT ALL ON SCHEMA public TO public;",
            conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<bool> VerifyRestoredDatabaseAsync(NpgsqlConnectionStringBuilder csb, CancellationToken ct)
    {
        try
        {
            var checkCsb = new NpgsqlConnectionStringBuilder(csb.ConnectionString) { Pooling = false };
            await using var conn = new NpgsqlConnection(checkCsb.ConnectionString);
            await conn.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand("SELECT COUNT(*) FROM public.users;", conn);
            var scalar = await cmd.ExecuteScalarAsync(ct);
            return Convert.ToInt64(scalar) >= 1L;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> TryRestoreDumpAsync(
        string pgRestoreExe,
        NpgsqlConnectionStringBuilder csb,
        string dumpPath,
        string tocPath,
        int clientMajor,
        int serverMajor,
        ILogger<BackupService> logger,
        CancellationToken ct)
    {
        NpgsqlConnection.ClearAllPools();
        await TerminateOtherDatabaseConnectionsAsync(csb, logger, ct);
        await ResetPublicSchemaAsync(csb, ct);

        var args = new List<string>
        {
            "--no-owner",
            "--no-privileges",
            "-L", tocPath,
            "-h", csb.Host ?? "127.0.0.1",
            "-p", csb.Port.ToString(),
            "-U", csb.Username ?? "kiot",
            "-d", csb.Database ?? "kiot_lite"
        };

        var strictSameOrNewerServer = serverMajor == 0 || clientMajor <= serverMajor;
        if (strictSameOrNewerServer)
        {
            args.Add("--single-transaction");
            args.Add("--exit-on-error");
        }

        args.Add(dumpPath);

        var res = await RunPgToolCaptureAsync(pgRestoreExe, args, csb.Password, ct);
        if (res.ExitCode == 0)
            return true;

        if (!strictSameOrNewerServer && IsOnlyToleratedCrossVersionRestoreError(res.Stderr, clientMajor, serverMajor))
        {
            logger.LogWarning(
                "pg_restore {ClientMajor} against PostgreSQL {ServerMajor} completed with tolerated transaction_timeout notice.",
                clientMajor,
                serverMajor);
            return true;
        }

        logger.LogError("pg_restore exited with code {ExitCode}: {Stderr}", res.ExitCode, res.Stderr);
        return false;
    }

    private async Task<BackupExclusiveLockGuard> AcquireExclusiveLockAsync(string busyMessage, CancellationToken ct)
    {
        if (!await OperationLock.WaitAsync(0, ct))
        {
            throw new DomainException(DomainErrorCodes.Conflict, busyMessage, 409);
        }

        FileStream? lockStream = null;
        try
        {
            var lockPath = Path.Combine(BackupDirectory, ".backup.lock");
            lockStream = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return new BackupExclusiveLockGuard(lockStream);
        }
        catch (IOException)
        {
            lockStream?.Dispose();
            OperationLock.Release();
            throw new DomainException(DomainErrorCodes.Conflict, busyMessage, 409);
        }
        catch
        {
            lockStream?.Dispose();
            OperationLock.Release();
            throw;
        }
    }

    private static async Task TerminateOtherDatabaseConnectionsAsync(
        NpgsqlConnectionStringBuilder targetCsb,
        ILogger<BackupService> logger,
        CancellationToken ct)
    {
        var dbName = targetCsb.Database;
        if (string.IsNullOrWhiteSpace(dbName))
            return;

        try
        {
            var adminCsb = new NpgsqlConnectionStringBuilder(targetCsb.ConnectionString)
            {
                Database = "postgres",
                Pooling = false
            };

            await using var conn = new NpgsqlConnection(adminCsb.ConnectionString);
            await conn.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand(
                "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @db AND pid <> pg_backend_pid();",
                conn);
            cmd.Parameters.AddWithValue("db", dbName);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not terminate existing sessions on {Database} before pg_restore; proceeding anyway.", dbName);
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

    private sealed class BackupExclusiveLockGuard(FileStream lockFile) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            try { lockFile.Dispose(); } catch { /* ignore */ }
            OperationLock.Release();
        }
    }

    private sealed class TempDirectoryCleanupStream(FileStream inner, string tempDir) : Stream
    {
        private int _disposed;

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => inner.Length;
        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        protected override void Dispose(bool disposing)
        {
            try
            {
                if (disposing)
                    inner.Dispose();
            }
            finally
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                    TryDeleteDirectory(tempDir);
                base.Dispose(disposing);
            }
        }

        public override async ValueTask DisposeAsync()
        {
            try
            {
                await inner.DisposeAsync();
            }
            finally
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                    TryDeleteDirectory(tempDir);
                await base.DisposeAsync();
            }
        }
    }

    private sealed record BackupStatusMetadata(
        DateTimeOffset CreatedAt,
        string FileName,
        long SizeBytes,
        int MinioObjectCount,
        bool? MinioIncluded = null);
}
