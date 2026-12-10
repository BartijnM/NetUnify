using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace NetUnify.Api.Persistence;

public static class StorageMaintenance
{
    public static async Task<bool> HandleAsync(WebApplication app, string? action,
        CancellationToken cancellationToken = default)
    {
        if (action is null) return false;
        var factory = app.Services.GetRequiredService<JobDbContextFactory>();
        switch (action)
        {
            case "migrate":
                await factory.MigrateAsync(cancellationToken);
                Console.WriteLine("Storage migrations applied.");
                break;
            case "check":
                await using (var db = await factory.CreateDbContextAsync(cancellationToken))
                {
                    var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToArray();
                    if (pending.Length != 0)
                        throw new InvalidOperationException("Apply the pending storage migrations before starting jobs.");
                    Console.WriteLine("StorageCheck:" + JsonSerializer.Serialize(new
                    {
                        provider = app.Services.GetRequiredService<JobStorageOptions>().Provider,
                        jobCount = await db.Jobs.LongCountAsync(cancellationToken),
                        publishedSnapshotCount = await db.PublishedDatasets.LongCountAsync(cancellationToken),
                        pendingMigrations = pending.Length
                    }));
                }
                break;
            default:
                throw new InvalidOperationException("storage-action must be migrate or check.");
        }
        return true;
    }
}
