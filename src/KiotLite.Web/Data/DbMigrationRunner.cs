using DbUp;

namespace KiotLite.Web.Data;

/// <summary>
/// SQL-First database migration runner backed by DbUp executing db/migrations/*.sql.
/// </summary>
public static class DbMigrationRunner
{
    public static void EnsureMigrated(string connectionString, string migrationsPath)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Database connection string is not configured.");

        if (!Directory.Exists(migrationsPath))
            throw new DirectoryNotFoundException($"SQL migrations directory not found: {migrationsPath}");

        var upgrader = DeployChanges.To
            .PostgresqlDatabase(connectionString)
            .WithScriptsFromFileSystem(migrationsPath)
            .WithTransactionPerScript()
            .WithVariablesDisabled()
            .LogToConsole()
            .Build();

        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
            throw new InvalidOperationException("DbUp migration failed.", result.Error);
    }

    public static string ResolveMigrationsPath(string contentRootPath)
    {
        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(contentRootPath, "db", "migrations")),
            Path.GetFullPath(Path.Combine(contentRootPath, "..", "..", "db", "migrations")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "db", "migrations"))
        };

        foreach (var path in candidates)
        {
            if (Directory.Exists(path))
                return path;
        }

        throw new DirectoryNotFoundException(
            $"Could not locate db/migrations from ContentRoot '{contentRootPath}'.");
    }
}
