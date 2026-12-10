using NetUnify.Api.Persistence;
using NetUnify.Api.Execution;
using NetUnify.Api.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers().AddJsonOptions(options =>
{
    options.JsonSerializerOptions.MaxDepth = 16;
    options.JsonSerializerOptions.UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow;
});
builder.Services.Configure<ApiBehaviorOptions>(options =>
    options.InvalidModelStateResponseFactory = context => new BadRequestObjectResult(
        ApiErrors.Problem(context.HttpContext, 400, "INVALID_REQUEST"))
        { ContentTypes = { "application/problem+json" } });
builder.Services.AddApiSecurity(builder.Configuration, builder.Environment);
builder.Services.AddSingleton<ApiCursor>();
builder.Services.AddScoped<ApiQueries>();
builder.Services.AddScoped<AssetQueries>();
builder.Services.AddScoped<SourceCatalog>();

builder.Services.AddScoped<NetUnify.Api.Services.ImportJobService>();
builder.Services.AddScoped<NetUnify.Api.Services.LianderJobExecutor>();

builder.Services.AddSingleton<NetUnify.Api.Storage.InMemoryImportJobStore>();
builder.Services.AddJobPersistence(builder.Configuration,
    builder.Environment.ContentRootPath, builder.Environment.IsDevelopment());
builder.Services.AddImportExecution(builder.Configuration, builder.Environment.ContentRootPath);

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();
_ = app.Services.GetRequiredService<ImportExecutionRegistration.WorkerConfigurationChecked>();

if (await StorageMaintenance.HandleAsync(app, builder.Configuration["storage-action"])
    || await NetUnify.Api.Security.AccountMaintenance.HandleAsync(app, builder.Configuration))
{
    await app.DisposeAsync();
    return;
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Gebouwde frontend op dezelfde origin (Frontend:DistPath; in Development frontend/dist als die bestaat).
var frontendDist = FrontendHosting.ResolveDistPath(builder.Configuration, app.Environment);

app.UseSecurityHeaders();
app.UseApiErrors();
app.UseHttpsRedirection();
app.UseFrontendFiles(frontendDist);
app.UseAuthentication();

app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();

app.MapGet("/health/live", () => Results.Ok(new { status = "live" })).AllowAnonymous();
app.MapGet("/health/ready", async (JobDbContextFactory factory, HttpContext context) =>
{
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
    timeout.CancelAfter(TimeSpan.FromSeconds(3));
    try
    {
        await using var db = factory.CreateDbContext();
        if (await db.Database.CanConnectAsync(timeout.Token)
            && !(await db.Database.GetPendingMigrationsAsync(timeout.Token)).Any())
            return Results.Ok(new { status = "ready" });
    }
    catch (Exception) when (!context.RequestAborted.IsCancellationRequested) { }
    return Results.Json(ApiErrors.Problem(context, 503, "STORAGE_UNAVAILABLE"),
        contentType: "application/problem+json", statusCode: 503);
}).AllowAnonymous();

if (app.Environment.IsDevelopment())
{
    app.MapGet("/dev/liander/sample", async (
        NetUnify.Api.Connectors.LianderConnector connector,
        CancellationToken cancellationToken) =>
    {
        var features = await connector.GetFeaturesAsync(cancellationToken);
        var jobId = Guid.Parse("00000000-0000-0000-0000-000000000010");

        var result = NetUnify.Api.Services.LianderImportProcessor.Process(
            features, jobId);

        var coordinateSamples = result.Assets.Take(1)
            .Select(asset =>
            {
                var projected =
                    NetUnify.Api.Mapping.RdToWgs84Transformer.ToWgs84(
                        asset.Geometry);

                var rdPoint = asset.Geometry.Coordinate;
                var wgs84Point = projected.Coordinate;

                return new
                {
                    asset.SourceRecordId,
                    rd = new
                    {
                        srid = asset.Geometry.SRID,
                        coordinates = new[] { rdPoint.X, rdPoint.Y }
                    },
                    wgs84 = new
                    {
                        srid = projected.SRID,
                        coordinates = new[] { wgs84Point.X, wgs84Point.Y }
                    }
                };
            })
            .ToArray();

        var geoJson =
            NetUnify.Api.Mapping.AssetGeoJsonMapper.CreateFeatureCollection(
                result.Assets);

        return Results.Ok(new
        {
            result.JobId,
            result.MappingVersion,
            counts = new
            {
                read = result.Read,
                accepted = result.Assets.Count,
                quarantined = result.Quarantine.Count
            },
            countsBalance =
                result.Read == result.Assets.Count + result.Quarantine.Count,
            errors = result.Quarantine,
            coordinateSamples,
            geoJson
        });
    });

    app.MapGet("/dev/liander/geojson", async (
        NetUnify.Api.Connectors.LianderConnector connector,
        CancellationToken cancellationToken) =>
    {
        var features = await connector.GetFeaturesAsync(cancellationToken);
        var jobId = Guid.Parse("00000000-0000-0000-0000-000000000010");

        var result = NetUnify.Api.Services.LianderImportProcessor.Process(
            features, jobId);

        var geoJson =
            NetUnify.Api.Mapping.AssetGeoJsonMapper.CreateFeatureCollection(
                result.Assets);

        return Results.Json(
            geoJson,
            contentType: "application/geo+json");
    });

    app.MapGet("/dev/enexis/sample", async (
        NetUnify.Api.Connectors.EnexisConnector connector,
        CancellationToken cancellationToken) =>
    {
        var response = await connector.GetResponseAsync(cancellationToken);
        var features = response.GetProperty("features");

        var jobId = Guid.Parse("00000000-0000-0000-0000-000000000020");

        var result =
            NetUnify.Api.Services.EnexisImportProcessor.Process(
                features, jobId);

        return Results.Ok(new
        {
            result.JobId,
            result.MappingVersion,
            counts = new
            {
                read = result.Read,
                accepted = result.Assets.Count,
                quarantined = result.Quarantine.Count
            },
            countsBalance =
                result.Read == result.Assets.Count + result.Quarantine.Count,
            errors = result.Quarantine,
            assetSamples = result.Assets.Take(3).Select(asset => new
            {
                asset.SourceRecordId,
                asset.Operator,
                asset.SourceDataset,
                asset.VoltageClass,
                asset.VoltageKv,
                asset.Material,
                geometryType = asset.Geometry.GeometryType,
                srid = asset.Geometry.SRID
            }).ToArray()
        });
    });

    app.MapGet("/dev/enexis/geojson", async (
        NetUnify.Api.Connectors.EnexisConnector connector,
        CancellationToken cancellationToken) =>
    {
        var response = await connector.GetResponseAsync(cancellationToken);
        var features = response.GetProperty("features");

        var jobId = Guid.Parse("00000000-0000-0000-0000-000000000020");

        var result =
            NetUnify.Api.Services.EnexisImportProcessor.Process(
                features, jobId);

        var geoJson =
            NetUnify.Api.Mapping.AssetGeoJsonMapper.CreateFeatureCollection(
                result.Assets);

        return Results.Json(
            geoJson,
            contentType: "application/geo+json");
    });

    app.MapGet("/dev/stedin/sample", async (
        NetUnify.Api.Connectors.StedinConnector connector,
        IWebHostEnvironment environment,
        CancellationToken cancellationToken) =>
    {
        var shapefilePath = Path.GetFullPath(Path.Combine(
            environment.ContentRootPath,
            "..",
            "..",
            "data",
            "stedin",
            "Middenspanningsverbindingen.shp"));

        var snapshotId = await connector.GetSnapshotIdAsync(
            shapefilePath, cancellationToken);

        var records = connector.ReadSample(
            shapefilePath, cancellationToken);

        var jobId = Guid.Parse("00000000-0000-0000-0000-000000000030");

        var result =
            NetUnify.Api.Services.StedinImportProcessor.Process(
                records, snapshotId, jobId);

        return Results.Ok(new
        {
            result.JobId,
            result.MappingVersion,
            snapshotId,
            counts = new
            {
                read = result.Read,
                accepted = result.Assets.Count,
                quarantined = result.Quarantine.Count
            },
            countsBalance =
                result.Read == result.Assets.Count + result.Quarantine.Count,
            errors = result.Quarantine,
            assetSamples = result.Assets.Take(3).Select(asset => new
            {
                asset.SourceRecordId,
                asset.Operator,
                asset.SourceDataset,
                asset.VoltageClass,
                asset.VoltageKv,
                asset.Material,
                geometryType = asset.Geometry.GeometryType,
                srid = asset.Geometry.SRID
            }).ToArray()
        });
    });

    app.MapGet("/dev/stedin/geojson", async (
        NetUnify.Api.Connectors.StedinConnector connector,
        IWebHostEnvironment environment,
        CancellationToken cancellationToken) =>
    {
        var shapefilePath = Path.GetFullPath(Path.Combine(
            environment.ContentRootPath,
            "..",
            "..",
            "data",
            "stedin",
            "Middenspanningsverbindingen.shp"));

        var snapshotId = await connector.GetSnapshotIdAsync(
            shapefilePath, cancellationToken);

        var records = connector.ReadSample(
            shapefilePath, cancellationToken);

        var jobId = Guid.Parse("00000000-0000-0000-0000-000000000030");

        var result =
            NetUnify.Api.Services.StedinImportProcessor.Process(
                records, snapshotId, jobId);

        var geoJson =
            NetUnify.Api.Mapping.AssetGeoJsonMapper.CreateFeatureCollection(
                result.Assets);

        return Results.Json(
            geoJson,
            contentType: "application/geo+json");
    });
    app.MapPost("/dev/jobs/sample", async (
        DurableJobService service, CancellationToken cancellationToken) =>
    {
        var submission = await service.SubmitAsync(new JobSubmission(
            "liander-lv-sample", "development", Guid.NewGuid().ToString("N")),
            cancellationToken);
        var job = submission.Job;
        return Results.Created($"/dev/jobs/{job.JobId}", new
        {
            job.JobId, status = job.Status.ToString().ToLowerInvariant()
        });
    });

    app.MapGet("/dev/jobs/{jobId:guid}", async (
        Guid jobId, DurableJobService service, CancellationToken cancellationToken) =>
    {
        var job = await service.GetAsync(jobId, cancellationToken);
        if (job is null) return Results.NotFound();
        return Results.Ok(new
        {
            job.JobId, job.Operator, job.Dataset, job.SourceProfile,
            status = job.Status.ToString().ToLowerInvariant(),
            job.SubmittedAt, job.StartedAt, job.FinishedAt, job.RetryOf,
            job.CancelRequested, job.ErrorCode, job.CountsAreFinal,
            counts = job.Read is null ? null : new
            {
                read = job.Read, accepted = job.Accepted, quarantined = job.Quarantined
            }
        });
    });
}

app.MapFrontendFallback(frontendDist);

app.Run();


public partial class Program { }
