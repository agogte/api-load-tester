using System.Net;
using System.Text;
using LoadTester.Api.Infrastructure;
using LoadTester.Api.Models;
using LoadTester.Api.Services;
using LoadTester.Api.Services.Engine;

namespace LoadTester.Api.Tests;

public class LatencyHistogramTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2047)]
    [InlineData(2048)]
    [InlineData(4095)]
    [InlineData(4096)]
    [InlineData(123_456)]
    [InlineData(30_000_000)]
    public void Bucket_upper_bound_is_within_0_1_percent(long value)
    {
        var upper = LatencyHistogram.HighestEquivalentValue(LatencyHistogram.IndexOf(value));
        Assert.True(upper >= value);
        Assert.True(upper - value <= Math.Max(1, value / 1000.0), $"{value} -> {upper}");
    }

    [Fact]
    public void Percentiles_on_uniform_values()
    {
        var h = new LatencyHistogram();
        for (int i = 1; i <= 10_000; i++) h.Record(i * 100); // 0.1ms .. 1000ms

        var stats = h.ToStats();
        Assert.Equal(0.1, stats.MinMs, 3);
        Assert.Equal(1000, stats.MaxMs, 1);
        Assert.InRange(stats.P50Ms, 499, 501.5);
        Assert.InRange(stats.P99Ms, 989, 991.5);
        Assert.InRange(stats.MeanMs, 500, 500.1);
    }

    [Fact]
    public void Empty_histogram_is_zero()
    {
        var stats = new LatencyHistogram().ToStats();
        Assert.Equal(0, stats.P99Ms);
    }
}

public class LoadScheduleTests
{
    [Fact]
    public void Constant_rate_sends_rate_times_duration()
    {
        var s = new LoadSchedule(50, 10, 0);
        Assert.Equal(500, s.TotalRequests);
        Assert.Equal(1, s.DueAt(0));          // first request immediately
        Assert.Equal(51, s.DueAt(1.0));
        Assert.Equal(500, s.DueAt(100));
        Assert.Equal(0.02, s.TimeOf(1), 9);
    }

    [Fact]
    public void Ramp_up_sends_half_during_ramp()
    {
        var s = new LoadSchedule(100, 10, 4);
        // 4s ramp: 100*4/2 = 200, then 6s * 100 = 600
        Assert.Equal(800, s.TotalRequests);
        Assert.Equal(50, s.RateAt(2), 9);
        Assert.Equal(100, s.RateAt(5), 9);
        for (long k = 1; k < 800; k += 37)
            Assert.Equal(k, s.CountAt(s.TimeOf(k)), 6);
    }
}

public class RequestBuilderTests
{
    private readonly RequestBuilderService _builder = new();

    [Fact]
    public void Builds_url_with_path_and_query_params_and_api_key()
    {
        var t = _builder.Build(new RequestSpec
        {
            Url = "https://api.example.com/users/{{id}}/posts?existing=1",
            PathParams = [new() { Key = "id", Value = "a b" }],
            QueryParams = [new() { Key = "page", Value = "2" }, new() { Key = "skip", Value = "x", Enabled = false }],
            Auth = new AuthSpec { Type = AuthType.ApiKey, ApiKeyName = "api_key", ApiKeyValue = "k&1", ApiKeyLocation = ApiKeyLocation.Query }
        });

        Assert.Equal("https://api.example.com/users/a%20b/posts?existing=1&page=2&api_key=k%261", t.Uri.AbsoluteUri);
    }

    [Fact]
    public void Basic_auth_and_json_body()
    {
        var t = _builder.Build(new RequestSpec
        {
            Method = "post",
            Url = "http://localhost/x",
            Headers = [new() { Key = "X-Trace", Value = "1" }, new() { Key = "Content-Type", Value = "ignored" }],
            Body = new BodySpec { Type = BodyType.Json, Content = """{"a":1}""" },
            Auth = new AuthSpec { Type = AuthType.Basic, Username = "u", Password = "p" }
        });

        using var msg = t.CreateMessage();
        Assert.Equal(HttpMethod.Post, msg.Method);
        Assert.Equal("Basic dTpw", msg.Headers.GetValues("Authorization").Single());
        Assert.Equal("1", msg.Headers.GetValues("X-Trace").Single());
        Assert.Equal("application/json", msg.Content!.Headers.ContentType!.MediaType);
        Assert.Equal("""{"a":1}""", Encoding.UTF8.GetString(t.Body!));
    }

    [Fact]
    public void Reports_all_validation_errors()
    {
        var ex = Assert.Throws<RequestValidationException>(() => _builder.Build(new RequestSpec
        {
            Method = "FETCH",
            Url = "/relative/{{missing}}",
            Body = new BodySpec { Type = BodyType.Json, Content = "{bad" },
            Auth = new AuthSpec { Type = AuthType.Bearer }
        }));

        Assert.Contains("request.method", ex.Errors.Keys);
        Assert.Contains("request.pathParams", ex.Errors.Keys);
        Assert.Contains("request.body.content", ex.Errors.Keys);
        Assert.Contains("request.auth.token", ex.Errors.Keys);
    }
}

public class GuardrailTests
{
    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.20.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.168.1.1", true)]
    [InlineData("::1", true)]
    [InlineData("8.8.8.8", false)]
    public void Private_address_detection(string ip, bool expected) =>
        Assert.Equal(expected, GuardrailService.IsPrivate(IPAddress.Parse(ip)));

    [Fact]
    public void Secrets_are_masked()
    {
        var masked = SecretMasker.Mask(new RequestSpec
        {
            Url = "http://x",
            Headers = [new() { Key = "Authorization", Value = "Bearer abc" }, new() { Key = "Accept", Value = "*/*" }],
            Auth = new AuthSpec { Type = AuthType.Basic, Username = "me", Password = "hunter2" }
        });

        Assert.DoesNotContain("abc", masked.Headers[0].Value);
        Assert.Equal("*/*", masked.Headers[1].Value);
        Assert.Equal("me", masked.Auth.Username);
        Assert.NotEqual("hunter2", masked.Auth.Password);
    }
}
