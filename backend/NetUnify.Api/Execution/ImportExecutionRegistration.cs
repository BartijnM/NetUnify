using Microsoft.Extensions.DependencyInjection.Extensions;
using NetUnify.Api.Connectors;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Execution;

public static class ImportExecutionRegistration
{
    public static IServiceCollection AddImportExecution(this IServiceCollection services,
        IConfiguration configuration, string contentRootPath)
    {
        var options = configuration.GetSection("Worker").Get<ImportWorkerOptions>() ?? new();
        options.StedinShapefilePath ??= Path.GetFullPath(Path.Combine(
            contentRootPath, "..", "..", "data", "stedin", "Middenspanningsverbindingen.shp"));
        services.AddSingleton(options);
        services.AddSingleton<ImportWorkerSignal>();
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.AddHttpClient<LianderConnector>(client =>
            client.Timeout = TimeSpan.FromSeconds(options.SourceHttpTimeoutSeconds));
        services.AddHttpClient<EnexisConnector>(client =>
            client.Timeout = TimeSpan.FromSeconds(options.SourceHttpTimeoutSeconds));
        services.AddScoped<StedinConnector>();
        services.AddScoped<IImportSourceExecutor, SourceImportExecutor>();
        services.AddScoped<ImportAttemptRunner>();
        services.AddScoped<DurableJobService>();
        services.AddSingleton(provider =>
        {
            options.Validate(provider.GetRequiredService<JobStorageOptions>());
            return new WorkerConfigurationChecked();
        });
        if (options.Enabled) services.AddHostedService<ImportWorker>();
        return services;
    }

    // Eager validation is performed by Program, including management/disabled-worker configurations.
    public sealed class WorkerConfigurationChecked;
}
