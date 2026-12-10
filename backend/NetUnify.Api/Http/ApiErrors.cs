using System.Data.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Http;

public sealed class ApiException(int status, string code) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

public static class ApiErrors
{
    public static ProblemDetails Problem(HttpContext context, int status, string code) => new()
    {
        Type = "about:blank", Title = "NetUnify request failed", Status = status,
        Detail = "De aanvraag kon niet worden uitgevoerd.", Instance = context.Request.Path,
        Extensions = { ["code"] = code, ["traceId"] = context.TraceIdentifier }
    };

    public static Task WriteAsync(HttpContext context, int status, string code)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (status == 429) context.Response.Headers.RetryAfter = "10";
        return Results.Json(Problem(context, status, code), statusCode: status,
            contentType: "application/problem+json").ExecuteAsync(context);
    }

    public static IApplicationBuilder UseApiErrors(this IApplicationBuilder app)
    {
        app.Use(async (context, next) =>
        {
            try { await next(context); }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
            {
                if (!context.Response.HasStarted) context.Response.StatusCode = 499;
            }
            catch (Exception ex) when (!context.Response.HasStarted)
            {
                var (status, code) = ex switch
                {
                    ApiException api => (api.Status, api.Code),
                    JobStorageException storage => (storage.Code switch
                    {
                        "JOB_NOT_FOUND" => 404, "QUEUE_FULL" => 429,
                        "IDEMPOTENCY_CONFLICT" or "INVALID_JOB_STATE" or "CANCEL_TOO_LATE"
                            or "MAPPING_VERSION_UNSUPPORTED" => 409,
                        _ => 400
                    }, storage.Code),
                    ArgumentException => (400, "INVALID_REQUEST"),
                    DbException or DbUpdateException => (503, "STORAGE_UNAVAILABLE"),
                    _ => (500, "INTERNAL_ERROR")
                };
                await WriteAsync(context, status, code);
            }
        });
        app.UseStatusCodePages(async context =>
        {
            var http = context.HttpContext;
            if (http.Request.Path.StartsWithSegments("/api")
                || http.Request.Path.StartsWithSegments("/health"))
                await WriteAsync(http, http.Response.StatusCode, http.Response.StatusCode switch
                {
                    401 => "UNAUTHORIZED", 403 => "FORBIDDEN", 404 => "NOT_FOUND",
                    405 => "METHOD_NOT_ALLOWED", 415 => "UNSUPPORTED_MEDIA_TYPE", _ => "INVALID_REQUEST"
                });
        });
        return app;
    }
}
