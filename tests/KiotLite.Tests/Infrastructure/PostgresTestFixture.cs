using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using KiotLite.Web.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace KiotLite.Tests.Infrastructure;

public sealed class PostgresTestFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string? _externalAdminConnString;
    private string? _externalTestDbName;
    private string? _ephemeralPgBinDir;
    private string? _ephemeralDataDir;

    public string ConnectionString { get; private set; } = string.Empty;

    public IDbContextFactory<AppDbContext> DbFactory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var externalBaseConn = Environment.GetEnvironmentVariable("KIOT_TEST_PG_CONNECTION");
        if (!string.IsNullOrWhiteSpace(externalBaseConn))
        {
            await InitializeExternalDatabaseAsync(externalBaseConn);
        }
        else if (IsDockerAvailable())
        {
            try
            {
                var builder = new PostgreSqlBuilder()
                    .WithImage("postgres:16")
                    .WithDatabase("kiot_lite_test")
                    .WithUsername("kiot")
                    .WithPassword("kiot_test_pw");

                if (OperatingSystem.IsWindows()
                    && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOCKER_HOST"))
                    && !File.Exists(@"\\.\pipe\docker_engine")
                    && File.Exists(@"\\.\pipe\dockerDesktopLinuxEngine"))
                {
                    builder = builder.WithDockerEndpoint("npipe:////./pipe/dockerDesktopLinuxEngine");
                }

                _container = builder.Build();
                await _container.StartAsync();
                ConnectionString = _container.GetConnectionString();
            }
            catch
            {
                if (_container is not null)
                {
                    try { await _container.DisposeAsync(); } catch { /* ignore */ }
                    _container = null;
                }

                if (FindLocalPostgresBinDir() is not null)
                {
                    await InitializeEphemeralLocalPostgresAsync();
                }
                else
                {
                    throw;
                }
            }
        }
        else
        {
            await InitializeEphemeralLocalPostgresAsync();
        }

        var migrationsPath = FindMigrationsPath();
        DbMigrationRunner.EnsureMigrated(ConnectionString, migrationsPath);

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        DbFactory = new SimpleDbContextFactory(options);
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
        else if (!string.IsNullOrWhiteSpace(_externalAdminConnString)
                 && !string.IsNullOrWhiteSpace(_externalTestDbName))
        {
            await using var conn = new NpgsqlConnection(_externalAdminConnString);
            await conn.OpenAsync();
            await using var termCmd = new NpgsqlCommand(
                "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @db AND pid <> pg_backend_pid();",
                conn);
            termCmd.Parameters.AddWithValue("db", _externalTestDbName);
            await termCmd.ExecuteNonQueryAsync();
            if (!System.Text.RegularExpressions.Regex.IsMatch(_externalTestDbName, "^kiot_test_[a-f0-9]{32}$"))
                throw new InvalidOperationException("Unexpected test database identifier.");
            await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_externalTestDbName}\";", conn);
            await dropCmd.ExecuteNonQueryAsync();
        }
        else if (!string.IsNullOrWhiteSpace(_ephemeralPgBinDir)
                 && !string.IsNullOrWhiteSpace(_ephemeralDataDir))
        {
            try
            {
                await RunProcessAsync(
                    Path.Combine(_ephemeralPgBinDir, "pg_ctl.exe"),
                    ["-D", _ephemeralDataDir, "-m", "immediate", "stop"],
                    captureOutput: false);
            }
            catch
            {
                // Best-effort cleanup of ephemeral test cluster
            }

            try
            {
                if (Directory.Exists(_ephemeralDataDir))
                    Directory.Delete(_ephemeralDataDir, recursive: true);
            }
            catch
            {
                // Ignore transient file locks on Windows
            }
        }
    }

    private static bool IsDockerAvailable()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DOCKER_HOST")))
            return true;

        if (OperatingSystem.IsWindows())
        {
            return File.Exists(@"\\.\pipe\docker_engine")
                   || File.Exists(@"\\.\pipe\dockerDesktopLinuxEngine");
        }

        return File.Exists("/var/run/docker.sock");
    }

    private async Task InitializeEphemeralLocalPostgresAsync()
    {
        var binDir = FindLocalPostgresBinDir()
            ?? throw new InvalidOperationException(
                "Docker is not running and no local PostgreSQL installation was found for integration tests.");

        _ephemeralPgBinDir = binDir;
        _ephemeralDataDir = Path.Combine(Path.GetTempPath(), $"kiot-pg-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_ephemeralDataDir);

        var port = GetFreeTcpPort();
        var logFile = Path.Combine(_ephemeralDataDir, "postgres.log");

        await RunProcessAsync(
            Path.Combine(binDir, "initdb.exe"),
            ["-D", _ephemeralDataDir, "-U", "kiot", "-E", "UTF8", "--locale-provider=icu", "--icu-locale=en-US", "--auth=trust", "--no-sync"],
            captureOutput: true);

        await RunProcessAsync(
            Path.Combine(binDir, "pg_ctl.exe"),
            ["-D", _ephemeralDataDir, "-l", logFile, "-o", $"-p {port} -h 127.0.0.1", "-w", "start"],
            captureOutput: false);

        var adminConn = $"Host=127.0.0.1;Port={port};Database=postgres;Username=kiot;Pooling=false";
        await using (var conn = new NpgsqlConnection(adminConn))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("CREATE DATABASE kiot_lite_test;", conn);
            await cmd.ExecuteNonQueryAsync();
        }

        ConnectionString = $"Host=127.0.0.1;Port={port};Database=kiot_lite_test;Username=kiot;Pooling=false";
    }

    private static string? FindLocalPostgresBinDir()
    {
        if (!OperatingSystem.IsWindows())
            return null;

        var pgRoot = @"C:\Program Files\PostgreSQL";
        if (!Directory.Exists(pgRoot))
            return null;

        return Directory.GetDirectories(pgRoot)
            .OrderByDescending(d => d)
            .Select(d => Path.Combine(d, "bin"))
            .FirstOrDefault(bin =>
                File.Exists(Path.Combine(bin, "initdb.exe"))
                && File.Exists(Path.Combine(bin, "pg_ctl.exe")));
    }

    private static int GetFreeTcpPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task RunProcessAsync(string fileName, IReadOnlyList<string> args, bool captureOutput)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = captureOutput,
            RedirectStandardError = captureOutput,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        foreach (var arg in args)
            psi.ArgumentList.Add(arg);

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException($"Failed to start process: {fileName}");

        string stdout = string.Empty;
        string stderr = string.Empty;
        if (captureOutput)
        {
            stdout = await proc.StandardOutput.ReadToEndAsync();
            stderr = await proc.StandardError.ReadToEndAsync();
        }

        await proc.WaitForExitAsync();

        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Process '{Path.GetFileName(fileName)}' exited with code {proc.ExitCode}.\nSTDOUT: {stdout}\nSTDERR: {stderr}");
        }
    }

    private async Task InitializeExternalDatabaseAsync(string baseConnString)
    {
        var csb = new NpgsqlConnectionStringBuilder(baseConnString);
        _externalAdminConnString = csb.ConnectionString;
        _externalTestDbName = $"kiot_test_{Guid.NewGuid():N}";

        await using var adminConn = new NpgsqlConnection(_externalAdminConnString);
        await adminConn.OpenAsync();
        await using var createCmd = new NpgsqlCommand($"CREATE DATABASE \"{_externalTestDbName}\";", adminConn);
        await createCmd.ExecuteNonQueryAsync();

        csb.Database = _externalTestDbName;
        ConnectionString = csb.ConnectionString;
    }

    private static string FindMigrationsPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "db", "migrations");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate db/migrations from test output directory.");
    }

    private sealed class SimpleDbContextFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
    }
}
