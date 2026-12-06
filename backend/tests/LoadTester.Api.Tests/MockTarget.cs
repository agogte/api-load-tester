using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LoadTester.Api.Tests;

/// <summary>A real Kestrel server on a random local port that the load tester can hit.</summary>
public sealed class MockTarget : IAsyncDisposable
{
    private readonly WebApplication _app;
    public ConcurrentQueue<(string Path, string? Authorization, string Query)> Requests { get; } = new();
    public int TokenRequests;

    private MockTarget(WebApplication app) => _app = app;

    public string BaseUrl { get; private set; } = "";

    public static async Task<MockTarget> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        var target = new MockTarget(app);

        app.Use(async (ctx, next) =>
        {
            target.Requests.Enqueue((ctx.Request.Path, ctx.Request.Headers.Authorization.ToString(), ctx.Request.QueryString.Value ?? ""));
            await next();
        });

        app.MapGet("/ok", () => Results.Text("ok"));
        app.MapGet("/slow", async (int ms) => { await Task.Delay(ms); return Results.Text("slow"); });
        app.MapGet("/status/{code:int}", (int code) => Results.StatusCode(code));
        app.MapPost("/echo", async (HttpRequest req) =>
        {
            using var reader = new StreamReader(req.Body);
            var body = await reader.ReadToEndAsync();
            return Results.Json(new { method = req.Method, contentType = req.ContentType, body, query = req.QueryString.Value });
        });
        app.MapGet("/items/{id}", (string id) => Results.Json(new { id }));
        app.MapPost("/token", (HttpRequest req) =>
        {
            Interlocked.Increment(ref target.TokenRequests);
            var form = req.Form;
            return form["client_id"] == "good" && form["client_secret"] == "secret"
                ? Results.Json(new { access_token = "tok-123", token_type = "bearer", expires_in = 3600 })
                : Results.Json(new { error = "invalid_client" }, statusCode: 401);
        });

        await app.StartAsync();
        target.BaseUrl = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return target;
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}
