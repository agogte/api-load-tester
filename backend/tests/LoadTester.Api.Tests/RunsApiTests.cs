using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using LoadTester.Api.Models;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LoadTester.Api.Tests;

/// <summary>End-to-end: the API (in-process) load tests a real Kestrel mock target.</summary>
public sealed class RunsApiTests : IClassFixture<WebApplicationFactory<Program>>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly HttpClient _api;
    private MockTarget _target = null!;

    public RunsApiTests(WebApplicationFactory<Program> factory) => _api = factory.CreateClient();

    public async Task InitializeAsync() => _target = await MockTarget.StartAsync();
    public async Task DisposeAsync() => await _target.DisposeAsync();

    [Fact]
    public async Task Runs_at_the_requested_rate_and_produces_reports()
    {
        var run = await StartAsync(new StartRunRequest
        {
            Name = "ok test",
            Request = new RequestSpec { Url = $"{_target.BaseUrl}/ok" },
            Load = new LoadProfile { RatePerSecond = 100, DurationSeconds = 2 }
        });

        var done = await WaitForEndAsync(run.Id);

        Assert.Equal(RunStatus.Completed, done.Status);
        Assert.Equal(200, done.Summary.TotalSent);
        Assert.Equal(200, done.Summary.Completed);
        Assert.Equal(100, done.Summary.SuccessRatePercent);
        Assert.Equal(200, done.Summary.StatusCodes["200"]);
        Assert.InRange(done.Summary.AchievedRps, 90, 110);
        Assert.True(done.Summary.Latency.P50Ms > 0);

        var series = await _api.GetFromJsonAsync<List<MetricsSnapshot>>($"/api/runs/{run.Id}/timeseries", Json);
        Assert.NotEmpty(series!);
        Assert.Equal(200, series!.Sum(s => s.Completed));

        var html = await _api.GetAsync($"/api/runs/{run.Id}/report");
        Assert.Equal(HttpStatusCode.OK, html.StatusCode);
        Assert.Equal("text/html", html.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith("attachment", html.Content.Headers.ContentDisposition!.ToString());
        Assert.Contains("ok test", await html.Content.ReadAsStringAsync());

        var csv = await _api.GetStringAsync($"/api/runs/{run.Id}/report?format=csv");
        Assert.StartsWith("second,timestamp", csv);

        var json = await _api.GetStringAsync($"/api/runs/{run.Id}/report?format=json");
        Assert.Contains("latencyDistribution", json);
    }

    [Fact]
    public async Task Counts_http_errors_as_failures()
    {
        var run = await StartAsync(new StartRunRequest
        {
            Request = new RequestSpec { Url = $"{_target.BaseUrl}/status/503" },
            Load = new LoadProfile { RatePerSecond = 20, DurationSeconds = 1 }
        });

        var done = await WaitForEndAsync(run.Id);
        Assert.Equal(20, done.Summary.Failed);
        Assert.Equal(0, done.Summary.SuccessRatePercent);
        Assert.Contains(done.Summary.ErrorSamples, e => e.Kind == "HttpStatus" && e.Message.Contains("503"));
    }

    [Fact]
    public async Task Timeouts_and_drops_are_reported()
    {
        var run = await StartAsync(new StartRunRequest
        {
            Request = new RequestSpec { Url = $"{_target.BaseUrl}/slow", QueryParams = [new() { Key = "ms", Value = "3000" }] },
            Load = new LoadProfile { RatePerSecond = 20, DurationSeconds = 1, TimeoutSeconds = 1, MaxConcurrency = 5 }
        });

        var done = await WaitForEndAsync(run.Id);
        Assert.Equal(5, done.Summary.TotalSent);
        Assert.Equal(15, done.Summary.Dropped);
        Assert.Equal(5, done.Summary.Errors["Timeout"]);
    }

    [Fact]
    public async Task Stop_cancels_a_run()
    {
        var run = await StartAsync(new StartRunRequest
        {
            Request = new RequestSpec { Url = $"{_target.BaseUrl}/ok" },
            Load = new LoadProfile { RatePerSecond = 10, DurationSeconds = 60 }
        });

        var conflict = await _api.PostAsJsonAsync("/api/runs", new StartRunRequest
        {
            Request = new RequestSpec { Url = $"{_target.BaseUrl}/ok" },
            Load = new LoadProfile()
        }, Json);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        await Task.Delay(500);
        var stop = await _api.PostAsync($"/api/runs/{run.Id}/stop", null);
        Assert.Equal(HttpStatusCode.Accepted, stop.StatusCode);

        var done = await WaitForEndAsync(run.Id);
        Assert.Equal(RunStatus.Cancelled, done.Status);
        Assert.InRange(done.Summary.TotalSent, 1, 30);
    }

    [Fact]
    public async Task OAuth2_token_is_fetched_once_and_sent()
    {
        var run = await StartAsync(new StartRunRequest
        {
            Request = new RequestSpec
            {
                Url = $"{_target.BaseUrl}/ok",
                Auth = new AuthSpec
                {
                    Type = AuthType.OAuth2ClientCredentials,
                    TokenUrl = $"{_target.BaseUrl}/token",
                    ClientId = "good",
                    ClientSecret = "secret"
                }
            },
            Load = new LoadProfile { RatePerSecond = 20, DurationSeconds = 1 }
        });

        var done = await WaitForEndAsync(run.Id);
        Assert.Equal(20, done.Summary.Succeeded);
        Assert.Equal(1, _target.TokenRequests);
        Assert.Contains(_target.Requests, r => r.Path == "/ok" && r.Authorization == "Bearer tok-123");
        Assert.NotEqual("secret", done.Request.Auth.ClientSecret);
    }

    [Fact]
    public async Task Bad_input_returns_validation_problem()
    {
        var res = await _api.PostAsJsonAsync("/api/runs", new StartRunRequest
        {
            Request = new RequestSpec { Url = "not a url" },
            Load = new LoadProfile { RatePerSecond = 0, DurationSeconds = 10 }
        }, Json);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var body = await res.Content.ReadAsStringAsync();
        Assert.Contains("load.ratePerSecond", body);
    }

    [Fact]
    public async Task Bad_oauth_credentials_fail_before_the_run_starts()
    {
        var res = await _api.PostAsJsonAsync("/api/runs", new StartRunRequest
        {
            Request = new RequestSpec
            {
                Url = $"{_target.BaseUrl}/ok",
                Auth = new AuthSpec { Type = AuthType.OAuth2ClientCredentials, TokenUrl = $"{_target.BaseUrl}/token", ClientId = "bad" }
            },
            Load = new LoadProfile()
        }, Json);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("401", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task External_targets_need_acknowledgement()
    {
        var res = await _api.PostAsJsonAsync("/api/requests/preview", new PreviewRequest
        {
            Request = new RequestSpec { Url = "http://8.8.8.8/" }
        }, Json);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("acknowledgeExternalTarget", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Preview_returns_full_response()
    {
        var res = await _api.PostAsJsonAsync("/api/requests/preview", new PreviewRequest
        {
            Request = new RequestSpec
            {
                Method = "POST",
                Url = $"{_target.BaseUrl}/echo",
                QueryParams = [new() { Key = "q", Value = "1" }],
                Body = new BodySpec { Type = BodyType.Json, Content = """{"hello":"world"}""" }
            }
        }, Json);

        res.EnsureSuccessStatusCode();
        var preview = await res.Content.ReadFromJsonAsync<PreviewResponse>(Json);
        Assert.Equal(200, preview!.StatusCode);
        Assert.Null(preview.Error);
        Assert.Contains("hello", preview.Body);
        Assert.Contains("?q=1", preview.Body);
        Assert.Contains("application/json", preview.Headers["Content-Type"]);
    }

    [Fact]
    public async Task Localhost_reaches_an_ipv4_only_server()
    {
        // MockTarget listens on 127.0.0.1 only; "localhost" may resolve to just ::1 on some systems.
        var url = _target.BaseUrl.Replace("127.0.0.1", "localhost") + "/ok";
        var res = await _api.PostAsJsonAsync("/api/requests/preview", new PreviewRequest
        {
            Request = new RequestSpec { Url = url }
        }, Json);

        var preview = await res.Content.ReadFromJsonAsync<PreviewResponse>(Json);
        Assert.Equal(200, preview!.StatusCode);
    }

    [Fact]
    public async Task Preview_reports_connection_refused()
    {
        var res = await _api.PostAsJsonAsync("/api/requests/preview", new PreviewRequest
        {
            Request = new RequestSpec { Url = "http://127.0.0.1:1/" },
            TimeoutSeconds = 5
        }, Json);

        var preview = await res.Content.ReadFromJsonAsync<PreviewResponse>(Json);
        Assert.Equal("ConnectionRefused", preview!.Error);
    }

    [Fact]
    public async Task Swagger_document_is_served()
    {
        var doc = await _api.GetStringAsync("/swagger/v1/swagger.json");
        Assert.Contains("/api/runs/{id}/report", doc);
    }

    private async Task<RunDetails> StartAsync(StartRunRequest request)
    {
        // Tests in this class share one API instance, which allows one active run at a time.
        await WaitForNoActiveRunAsync();
        var res = await _api.PostAsJsonAsync("/api/runs", request, Json);
        Assert.True(res.StatusCode == HttpStatusCode.Accepted, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<RunDetails>(Json))!;
    }

    private async Task<RunDetails> WaitForEndAsync(Guid id)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            var run = await _api.GetFromJsonAsync<RunDetails>($"/api/runs/{id}", Json);
            if (run!.Status is RunStatus.Completed or RunStatus.Cancelled or RunStatus.Failed)
                return run;
            await Task.Delay(100);
        }
        throw new TimeoutException($"Run {id} did not finish.");
    }

    private async Task WaitForNoActiveRunAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            var res = await _api.GetAsync("/api/runs/active");
            if (res.StatusCode == HttpStatusCode.NoContent) return;
            await Task.Delay(100);
        }
        throw new TimeoutException("Another run is still active.");
    }
}
