using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace NetUnify.Api.Persistence;

public sealed class JobDbContextFactory : IDbContextFactory<NetUnifyDbContext>
{
    private readonly JobStorageOptions _options;

    public JobDbContextFactory(JobStorageOptions options)
    {
        options.Validate();
        _options = options;
    }

    public NetUnifyDbContext CreateDbContext() => _options.Provider == "Sqlite"
        ? new SqliteJobDbContext(new DbContextOptionsBuilder<SqliteJobDbContext>()
            .UseSqlite(_options.ConnectionString).Options)
        : new SqlServerJobDbContext(new DbContextOptionsBuilder<SqlServerJobDbContext>()
            .UseSqlServer(_options.ConnectionString, sql => sql.EnableRetryOnFailure(3)).Options);

    public Task<NetUnifyDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CreateDbContext());
    }

    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        await using var db = CreateDbContext();
        await db.Database.MigrateAsync(cancellationToken);
    }
}

public static class JobPersistenceRegistration
{
    public static IServiceCollection AddJobPersistence(this IServiceCollection services,
        IConfiguration configuration, string contentRootPath, bool allowDefaultSqlite = false)
    {
        var options = configuration.GetSection("Storage").Get<JobStorageOptions>()
            ?? new JobStorageOptions();
        if (string.IsNullOrWhiteSpace(options.ConnectionString) && options.Provider == "Sqlite")
        {
            if (!allowDefaultSqlite)
                throw new InvalidOperationException("Configure an explicit database outside Development.");
            var directory = Path.GetFullPath(Path.Combine(contentRootPath, "..", "..", "data"));
            Directory.CreateDirectory(directory);
            options.ConnectionString = new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(directory, "netunify.db"),
                ForeignKeys = true,
                DefaultTimeout = 30
            }.ToString();
        }
        options.Validate();
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.AddSingleton(options);
        services.AddSingleton<JobDbContextFactory>();
        services.AddSingleton<IDbContextFactory<NetUnifyDbContext>>(
            provider => provider.GetRequiredService<JobDbContextFactory>());
        services.AddScoped<IDurableImportJobRepository, EfImportJobRepository>();
        return services;
    }
}

public sealed class SqliteDesignTimeFactory : IDesignTimeDbContextFactory<SqliteJobDbContext>
{
    public SqliteJobDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SqliteJobDbContext>()
            .UseSqlite(Environment.GetEnvironmentVariable("NETUNIFY_SQLITE_DESIGN_CONNECTION")
                ?? "Data Source=:memory:").Options);
}

public sealed class SqlServerDesignTimeFactory : IDesignTimeDbContextFactory<SqlServerJobDbContext>
{
    public SqlServerJobDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SqlServerJobDbContext>()
            .UseSqlServer(Environment.GetEnvironmentVariable("NETUNIFY_SQLSERVER_TEST_CONNECTION")
                ?? "Server=localhost;Database=NetUnifyDesign;Integrated Security=true;TrustServerCertificate=true")
            .Options);
}
