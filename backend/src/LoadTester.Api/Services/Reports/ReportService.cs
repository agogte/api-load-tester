using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LoadTester.Api.Models;
using LoadTester.Api.Services.Engine;

namespace LoadTester.Api.Services.Reports;

public sealed record ReportFile(byte[] Content, string ContentType, string FileName);

public interface IReportService
{
    ReportFile Generate(LoadRun run, ReportFormat format);
}

public sealed class ReportService : IReportService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    // For JSON shown inside the HTML report: the text is HTML-encoded on output, so the
    // default \u0022-style escaping only hurts readability.
    private static readonly JsonSerializerOptions DisplayJsonOptions = new(JsonOptions)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public ReportFile Generate(LoadRun run, ReportFormat format)
    {
        var baseName = $"load-test-{Slug(run.Name)}-{run.StartedAt:yyyyMMdd-HHmmss}";
        return format switch
        {
            ReportFormat.Json => new ReportFile(JsonReport(run), "application/json", $"{baseName}.json"),
            ReportFormat.Csv => new ReportFile(CsvReport(run), "text/csv", $"{baseName}.csv"),
            _ => new ReportFile(HtmlReport(run), "text/html", $"{baseName}.html")
        };
    }

    // ---------- JSON ----------

    private static byte[] JsonReport(LoadRun run)
    {
        var report = new
        {
            generatedAt = DateTimeOffset.UtcNow,
            run = run.ToDetails(),
            timeseries = run.Snapshots,
            latencyDistribution = run.Metrics.Total.Latency.Buckets()
                .Select(b => new { upperMs = Math.Round(b.UpperMs, 3), count = b.Count })
        };
        return JsonSerializer.SerializeToUtf8Bytes(report, JsonOptions);
    }

    // ---------- CSV ----------

    private static byte[] CsvReport(LoadRun run)
    {
        var sb = new StringBuilder();
        sb.AppendLine("second,timestamp,target_rps,sent,completed,succeeded,failed,dropped,in_flight,bytes_received," +
                      "min_ms,mean_ms,p50_ms,p75_ms,p90_ms,p95_ms,p99_ms,p999_ms,max_ms,status_codes,errors");
        foreach (var s in run.Snapshots)
        {
            var l = s.Latency;
            sb.Append(Inv, $"{s.Second},{s.Timestamp:O},{s.TargetRps},{s.Sent},{s.Completed},{s.Succeeded},{s.Failed},{s.Dropped},{s.InFlight},{s.BytesReceived},");
            sb.Append(Inv, $"{l.MinMs},{l.MeanMs},{l.P50Ms},{l.P75Ms},{l.P90Ms},{l.P95Ms},{l.P99Ms},{l.P999Ms},{l.MaxMs},");
            sb.Append(Csv(string.Join(" ", s.StatusCodes.Select(kv => $"{kv.Key}:{kv.Value}")))).Append(',');
            sb.AppendLine(Csv(string.Join(" ", s.Errors.Select(kv => $"{kv.Key}:{kv.Value}"))));
        }
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static string Csv(string value) =>
        value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;

    // ---------- HTML ----------

    private static byte[] HtmlReport(LoadRun run)
    {
        var d = run.ToDetails();
        var s = d.Summary;
        // The last snapshot can cover a partial second past the planned duration, which would
        // draw a false cliff at the end of the charts. The totals above still include it.
        var full = run.Snapshots.Where(x => x.Second <= run.Load.DurationSeconds).ToList();
        IReadOnlyList<MetricsSnapshot> snaps = full.Count > 1 ? full : run.Snapshots;
        var req = d.Request;
        var load = d.Load;
        static string H(object? v) => WebUtility.HtmlEncode(Convert.ToString(v, Inv) ?? "");
        static string N(double v, string f = "0.##") => v.ToString(f, Inv);

        var sb = new StringBuilder();
        sb.Append($$"""
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Load test report: {{H(d.Name)}}</title>
<style>
  :root { --fg:#1d1d1f; --muted:#6e6e73; --line:#e5e5ea; --bg:#fff; --card:#f5f5f7;
          --blue:#0a84ff; --green:#30a46c; --orange:#f5a524; --red:#e5484d; --purple:#8e4ec6; }
  @media (prefers-color-scheme: dark) {
    :root { --fg:#f5f5f7; --muted:#a1a1a6; --line:#38383a; --bg:#1c1c1e; --card:#2c2c2e; }
  }
  * { box-sizing:border-box }
  body { margin:0; font:14px/1.5 -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif; color:var(--fg); background:var(--bg); }
  main { max-width:1100px; margin:0 auto; padding:32px 24px 64px; }
  h1 { font-size:26px; margin:0 0 4px; } h2 { font-size:18px; margin:36px 0 12px; }
  .muted { color:var(--muted); }
  .badge { display:inline-block; padding:2px 10px; border-radius:999px; font-size:12px; font-weight:600; background:var(--card); }
  .grid { display:grid; grid-template-columns:repeat(auto-fit, minmax(160px, 1fr)); gap:12px; }
  .card { background:var(--card); border-radius:12px; padding:14px 16px; }
  .card .label { font-size:12px; color:var(--muted); } .card .value { font-size:22px; font-weight:600; font-variant-numeric:tabular-nums; }
  table { width:100%; border-collapse:collapse; font-variant-numeric:tabular-nums; }
  th, td { text-align:left; padding:8px 10px; border-bottom:1px solid var(--line); vertical-align:top; }
  th { font-size:12px; color:var(--muted); font-weight:600; }
  code { font:12px ui-monospace, SFMono-Regular, Menlo, monospace; word-break:break-all; }
  pre { background:var(--card); padding:12px; border-radius:8px; overflow:auto; font-size:12px; white-space:pre-wrap; overflow-wrap:anywhere; }
  .chart { background:var(--card); border-radius:12px; padding:12px 12px 4px; margin-bottom:12px; }
  .chart svg { width:100%; height:auto; display:block; }
  .legend { display:flex; gap:16px; font-size:12px; color:var(--muted); padding:4px 8px 8px; flex-wrap:wrap; }
  .legend i { display:inline-block; width:10px; height:10px; border-radius:2px; margin-right:6px; vertical-align:-1px; }
  .two { display:grid; grid-template-columns:minmax(0,1fr) minmax(0,1fr); gap:12px; } .two > * { min-width:0; } @media (max-width:800px){ .two { grid-template-columns:1fr; } }
</style>
</head>
<body><main>
<h1>{{H(d.Name)}}</h1>
<div class="muted"><span class="badge">{{H(d.Status)}}</span> &nbsp;
  <code>{{H(req.Method.ToUpperInvariant())}} {{H(req.Url)}}</code><br>
  Started {{H(d.StartedAt.ToString("u", Inv))}}{{(d.EndedAt is { } ended ? $" · ended {H(ended.ToString("u", Inv))}" : "")}} ·
  {{N(load.RatePerSecond)}} req/s target for {{load.DurationSeconds}}s{{(load.RampUpSeconds > 0 ? $" ({load.RampUpSeconds}s ramp-up)" : "")}}
</div>
{{(d.FailureReason is null ? "" : $"<p style=\"color:var(--red)\"><strong>Run failed:</strong> {H(d.FailureReason)}</p>")}}

<h2>Summary</h2>
<div class="grid">
  <div class="card"><div class="label">Requests completed</div><div class="value">{{s.Completed.ToString("N0", Inv)}}</div></div>
  <div class="card"><div class="label">Achieved throughput</div><div class="value">{{N(s.AchievedRps)}} <small>req/s</small></div></div>
  <div class="card"><div class="label">Success rate</div><div class="value">{{N(s.SuccessRatePercent)}}%</div></div>
  <div class="card"><div class="label">p50 latency</div><div class="value">{{N(s.Latency.P50Ms)}} <small>ms</small></div></div>
  <div class="card"><div class="label">p95 latency</div><div class="value">{{N(s.Latency.P95Ms)}} <small>ms</small></div></div>
  <div class="card"><div class="label">p99 latency</div><div class="value">{{N(s.Latency.P99Ms)}} <small>ms</small></div></div>
  <div class="card"><div class="label">Failed</div><div class="value">{{s.Failed.ToString("N0", Inv)}}</div></div>
  <div class="card"><div class="label">Dropped (client at max concurrency)</div><div class="value">{{s.Dropped.ToString("N0", Inv)}}</div></div>
</div>

""");

        if (snaps.Count > 0)
        {
            sb.Append("<h2>Over time</h2>");
            sb.Append(LineChart("Throughput (req/s)", snaps,
                [("Target", "var(--muted)", x => x.TargetRps), ("Completed", "var(--blue)", x => x.Completed), ("Failed", "var(--red)", x => x.Failed)]));
            sb.Append(LineChart("Latency (ms)", snaps,
                [("p50", "var(--green)", x => x.Latency.P50Ms), ("p95", "var(--orange)", x => x.Latency.P95Ms), ("p99", "var(--red)", x => x.Latency.P99Ms)]));
        }

        sb.Append("""<div class="two"><div><h2>Latency percentiles</h2><table><tr><th>Percentile</th><th>Latency (ms)</th></tr>""");
        foreach (var (label, value) in new[]
                 {
                     ("Min", s.Latency.MinMs), ("Mean", s.Latency.MeanMs), ("p50", s.Latency.P50Ms), ("p75", s.Latency.P75Ms),
                     ("p90", s.Latency.P90Ms), ("p95", s.Latency.P95Ms), ("p99", s.Latency.P99Ms), ("p99.9", s.Latency.P999Ms), ("Max", s.Latency.MaxMs)
                 })
            sb.Append(Inv, $"<tr><td>{label}</td><td>{N(value, "0.###")}</td></tr>");
        sb.Append("</table></div><div><h2>Responses</h2><table><tr><th>Result</th><th>Count</th><th>Share</th></tr>");

        var outcomes = s.StatusCodes.Select(kv => (Label: $"HTTP {kv.Key}", Count: kv.Value))
            .Concat(s.Errors.Select(kv => (Label: kv.Key, Count: kv.Value)))
            .OrderByDescending(x => x.Count).ToList();
        if (outcomes.Count == 0) sb.Append("<tr><td colspan=3 class=muted>No responses</td></tr>");
        foreach (var (label, count) in outcomes)
            sb.Append(Inv, $"<tr><td>{H(label)}</td><td>{count:N0}</td><td>{(s.Completed > 0 ? N(count * 100.0 / s.Completed) : "0")}%</td></tr>");
        sb.Append("</table></div></div>");

        if (s.ErrorSamples.Count > 0)
        {
            sb.Append("<h2>Errors</h2><table><tr><th>Kind</th><th>Message</th><th>Count</th></tr>");
            foreach (var e in s.ErrorSamples)
                sb.Append(Inv, $"<tr><td>{H(ErrorLabel(e.Kind, e.Message))}</td><td><code>{H(e.Message)}</code></td><td>{e.Count:N0}</td></tr>");
            sb.Append("</table>");
        }

        sb.Append("<h2>Configuration</h2><div class=\"two\"><div><table>");
        void Row(string k, object? v) => sb.Append($"<tr><th>{H(k)}</th><td>{H(v)}</td></tr>");
        Row("Rate", $"{load.RatePerSecond} req/s");
        Row("Duration", $"{load.DurationSeconds}s");
        Row("Ramp-up", $"{load.RampUpSeconds}s");
        Row("Max concurrency", load.MaxConcurrency);
        Row("Timeout", $"{load.TimeoutSeconds}s");
        Row("HTTP version", load.HttpVersion == HttpVersionPreference.Http2 ? "HTTP/2" : "HTTP/1.1");
        Row("Max connections/server", load.MaxConnectionsPerServer == 0 ? "No limit" : load.MaxConnectionsPerServer);
        Row("Follow redirects", load.FollowRedirects ? "Yes" : "No");
        Row("Ignore TLS errors", load.IgnoreTlsErrors ? "Yes" : "No");
        Row("Auth", req.Auth.Type);
        sb.Append("</table></div><div>");
        sb.Append("<h3 style=\"margin-top:0\">Request (secrets masked)</h3><pre>")
          .Append(H(JsonSerializer.Serialize(req, DisplayJsonOptions)))
          .Append("</pre></div></div>");

        sb.Append(Inv, $"<p class=\"muted\" style=\"margin-top:40px\">Generated {DateTimeOffset.UtcNow:u} · Run {d.Id}</p></main></body></html>");
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    /// <summary>Names an HTTP status error by what it means; other kinds are split into words.</summary>
    internal static string ErrorLabel(string kind, string message)
    {
        if (kind != "HttpStatus")
            return System.Text.RegularExpressions.Regex.Replace(kind, "([a-z])([A-Z])", "$1 $2");
        var m = System.Text.RegularExpressions.Regex.Match(message, @"\b([1-5]\d\d)\b");
        var code = m.Success ? int.Parse(m.Groups[1].Value, Inv) : 0;
        return code switch
        {
            429 => "Rate limited",
            401 or 403 => "Unauthorized",
            >= 500 => "Server error",
            >= 400 => "Client error",
            _ => "HTTP status",
        };
    }

    /// <summary>Simple inline SVG line chart, so the report has no external dependencies.</summary>
    private static string LineChart(string title, IReadOnlyList<MetricsSnapshot> snaps,
        (string Name, string Color, Func<MetricsSnapshot, double> Value)[] series)
    {
        const int w = 1000, h = 260, padL = 56, padR = 16, padT = 16, padB = 32;
        double maxY = series.SelectMany(se => snaps.Select(se.Value)).DefaultIfEmpty(0).Max();
        maxY = NiceCeiling(maxY <= 0 ? 1 : maxY);
        int maxX = Math.Max(1, snaps[^1].Second);

        double X(int second) => padL + (second - (snaps.Count == 1 ? 0 : 1)) * (w - padL - padR) / (double)Math.Max(1, maxX - (snaps.Count == 1 ? 0 : 1));
        double Y(double v) => padT + (h - padT - padB) * (1 - v / maxY);

        var sb = new StringBuilder();
        sb.Append(Inv, $"<div class=\"chart\"><div style=\"font-weight:600;padding:2px 8px 6px\">{WebUtility.HtmlEncode(title)}</div>");
        sb.Append(Inv, $"<svg viewBox=\"0 0 {w} {h}\" role=\"img\" aria-label=\"{WebUtility.HtmlEncode(title)}\">");

        for (int i = 0; i <= 4; i++)
        {
            double v = maxY * i / 4, y = Y(v);
            sb.Append(Inv, $"<line x1=\"{padL}\" x2=\"{w - padR}\" y1=\"{y:0.#}\" y2=\"{y:0.#}\" stroke=\"var(--line)\" />");
            sb.Append(Inv, $"<text x=\"{padL - 8}\" y=\"{y + 4:0.#}\" text-anchor=\"end\" font-size=\"12\" fill=\"var(--muted)\">{v:0.##}</text>");
        }
        int step = Math.Max(1, (int)Math.Ceiling(maxX / 10.0));
        foreach (var s in snaps.Where(s => s.Second % step == 0 || s.Second == 1))
            sb.Append(Inv, $"<text x=\"{X(s.Second):0.#}\" y=\"{h - 8}\" text-anchor=\"middle\" font-size=\"12\" fill=\"var(--muted)\">{s.Second}s</text>");

        foreach (var (name, color, value) in series)
        {
            var dash = name == "Target" ? " stroke-dasharray=\"6 4\"" : "";
            var points = string.Join(" ", snaps.Select(s => string.Create(Inv, $"{X(s.Second):0.#},{Y(value(s)):0.#}")));
            sb.Append(Inv, $"<polyline fill=\"none\" stroke=\"{color}\" stroke-width=\"2\" stroke-linejoin=\"round\"{dash} points=\"{points}\" />");
        }
        sb.Append("</svg><div class=\"legend\">");
        foreach (var (name, color, _) in series)
            sb.Append(Inv, $"<span><i style=\"background:{color}\"></i>{WebUtility.HtmlEncode(name)}</span>");
        sb.Append("</div></div>");
        return sb.ToString();
    }

    private static double NiceCeiling(double v)
    {
        double mag = Math.Pow(10, Math.Floor(Math.Log10(v)));
        double n = v / mag;
        double nice = n <= 1 ? 1 : n <= 2 ? 2 : n <= 2.5 ? 2.5 : n <= 5 ? 5 : 10;
        return nice * mag;
    }

    private static string Slug(string name)
    {
        var chars = name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = string.Join("-", new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return slug.Length == 0 ? "run" : slug.Length > 40 ? slug[..40] : slug;
    }
}
