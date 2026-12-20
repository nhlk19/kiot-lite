using KiotLite.Tests.Infrastructure;
using KiotLite.Web.Data;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Minio;
using Npgsql;

namespace KiotLite.Tests.Integration;

[Collection(nameof(PostgresCollection))]
public sealed class BackupRestoreTests(PostgresTestFixture fixture)
{
    [Fact]
    public async Task CreateBackupAndRestoreFromStream_RoundTripsDatabaseAndSearchFunctions()
    {
        var isoDbName = $"kiot_bktest_{Guid.NewGuid():N}";
        var csb = new NpgsqlConnectionStringBuilder(fixture.ConnectionString);
        var adminCsb = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = "postgres", Pooling = false };

        await using (var adminConn = new NpgsqlConnection(adminCsb.ConnectionString))
        {
            await adminConn.OpenAsync();
            await using var createCmd = new NpgsqlCommand($"CREATE DATABASE \"{isoDbName}\";", adminConn);
            await createCmd.ExecuteNonQueryAsync();
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), $"kiot-bk-int-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        try
        {
            csb.Database = isoDbName;
            var isoConnStr = csb.ConnectionString;
            DbMigrationRunner.EnsureMigrated(isoConnStr, FindMigrationsDir());

            var dbOptions = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(isoConnStr).Options;
            IDbContextFactory<AppDbContext> isoFactory = new TestDbContextFactory(dbOptions);

            // 1. Seed a unique product before taking backup
            await using (var db = await isoFactory.CreateDbContextAsync())
            {
                db.Products.Add(new Product
                {
                    Sku = "SP-BK-RESTORE-1",
                    Name = "Dầu nhớt Castrol Phục Hồi",
                    BaseUomName = "Chai",
                    OnHandQty = 12m,
                    AvgCostPrice = 95_000m,
                    IsActive = true
                });
                await db.SaveChangesAsync();
            }

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = isoConnStr,
                    ["Backup:Directory"] = tempRoot,
                    ["Minio:Bucket"] = "kiot-lite-images"
                })
                .Build();

            var minio = new MinioClient()
                .WithEndpoint("127.0.0.1:59999")
                .WithCredentials("test", "test")
                .Build();

            var backupSvc = new BackupService(
                config,
                minio,
                new StubWebHostEnvironment(tempRoot),
                NullLogger<BackupService>.Instance);

            // 2. Create real .tar.gz backup
            await using var backupResult = await backupSvc.CreateBackupStreamAsync();
            Assert.EndsWith(".tar.gz", backupResult.FileName);

            using var archiveMem = new MemoryStream();
            await backupResult.Stream.CopyToAsync(archiveMem);
            archiveMem.Position = 0;

            // 3. Mutate DB after backup: delete seeded product and insert rogue product
            await using (var db = await isoFactory.CreateDbContextAsync())
            {
                await db.Products.Where(p => p.Sku == "SP-BK-RESTORE-1").ExecuteDeleteAsync();
                db.Products.Add(new Product
                {
                    Sku = "SP-ROGUE-AFTER-BACKUP",
                    Name = "Sản phẩm phát sinh sau sao lưu",
                    BaseUomName = "Cái",
                    IsActive = true
                });
                await db.SaveChangesAsync();
            }

            // 4. Restore from backup archive
            var restoreRes = await backupSvc.RestoreFromStreamAsync(archiveMem);
            Assert.Equal(isoDbName, restoreRes.DatabaseName);

            // 5. Verify pre-backup product is restored, rogue product is gone, and search functions work
            await using (var db = await isoFactory.CreateDbContextAsync())
            {
                var restored = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Sku == "SP-BK-RESTORE-1");
                Assert.NotNull(restored);
                Assert.Equal(12m, restored.OnHandQty);
                Assert.Equal(95_000m, restored.AvgCostPrice);
                Assert.Contains("dau nhot castrol phuc hoi", restored.SearchText);

                var rogue = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Sku == "SP-ROGUE-AFTER-BACKUP");
                Assert.Null(rogue);

                var adminCount = await db.Users.AsNoTracking().CountAsync();
                Assert.True(adminCount >= 1);
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            try
            {
                await using var adminConn = new NpgsqlConnection(adminCsb.ConnectionString);
                await adminConn.OpenAsync();
                await using var termCmd = new NpgsqlCommand(
                    "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @db AND pid <> pg_backend_pid();",
                    adminConn);
                termCmd.Parameters.AddWithValue("db", isoDbName);
                await termCmd.ExecuteNonQueryAsync();
                await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{isoDbName}\";", adminConn);
                await dropCmd.ExecuteNonQueryAsync();
            }
            catch
            {
                // Best-effort isolated DB cleanup
            }

            if (Directory.Exists(tempRoot))
            {
                try { Directory.Delete(tempRoot, recursive: true); } catch { /* ignore */ }
            }
        }
    }

    private static string FindMigrationsDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "db", "migrations");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate db/migrations.");
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
    }

    private sealed class StubWebHostEnvironment(string contentRoot) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "KiotLite.Web";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = contentRoot;
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = contentRoot;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
