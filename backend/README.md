# API Load Tester: backend

ASP.NET Core (.NET 10) API that runs HTTP load tests and serves Swagger at `/swagger`.

## Run it

```bash
dotnet run --project src/LoadTester.Api --launch-profile http
```

Then open http://localhost:5080/swagger.

With Docker:

```bash
docker build -t api-load-tester .
docker run -p 8080:8080 api-load-tester
```

To run the API and the web UI together, use `docker compose up --build` from the repository root (UI on http://localhost:3000).

Tests (unit tests plus end-to-end runs against an in-process mock server):

```bash
dotnet test LoadTester.slnx
```

## Try it from Swagger

`POST /api/runs`:

```json
{
  "name": "Health check",
  "request": { "method": "GET", "url": "http://localhost:5080/health" },
  "load": { "ratePerSecond": 200, "durationSeconds": 10, "rampUpSeconds": 2 }
}
```

Then:
- `GET /api/runs/{id}` returns the status and running totals
- `GET /api/runs/{id}/timeseries` returns per-second metrics
- `POST /api/runs/{id}/stop` stops the run gracefully
- `GET /api/runs/{id}/report?format=html|json|csv` downloads the report once the run has finished

`POST /api/requests/preview` sends a request once and returns the full response, so you can check a config before loading a server with it.

## Layout

The request flows **Controller → Orchestrator → Service → Client**.

| Layer | Folder | Job |
|---|---|---|
| Controllers | `Controllers/` | HTTP only: routing, status codes, file downloads |
| Orchestrators | `Orchestrators/` | Validates input and coordinates services for each use case (start run, preview, report) |
| Services | `Services/` | Business logic: request building, auth, guardrails, the load engine, reports, in-memory run registry |
| Clients | `Clients/` | The only code that talks to external APIs. `IHttpApiClient` provides a never-throwing `SendAsync` for load traffic and typed helpers (`GetAsync<T>`, `PostJsonAsync`, `PostFormAsync`, `GetFromBodyAsync<T>`) for ordinary calls such as OAuth token endpoints |

There's no database. Runs are kept in memory (the last 50, set by `LoadTester:MaxRunsInHistory`) until the process restarts. Download a report to keep one.

### How the engine works
- **Open-loop schedule**: requests go out at the target rate whether or not earlier ones have returned, with an optional linear ramp-up.
- **Latency is measured from the scheduled send time**, so a slow server or a saturated client shows up in the numbers rather than hiding (coordinated omission).
- **Max concurrency**: once that many requests are in flight, extra scheduled requests are counted as *dropped*. That means the client, not the server, is the bottleneck.
- Percentiles come from a lock-free log-bucketed histogram (under 0.1% error, fixed memory).
- Live updates: SignalR hub at `/hubs/runs` (`JoinRun(runId)`, then `Snapshot`, `StatusChanged` and `RunCompleted` messages).

## Configuration (`appsettings.json` → `LoadTester`)

| Setting | Default | |
|---|---|---|
| `MaxRatePerSecond` | 20000 | Hard cap on rate |
| `MaxDurationSeconds` | 3600 | Hard cap on duration |
| `MaxConcurrency` | 10000 | Hard cap on in-flight requests |
| `MaxTimeoutSeconds` | 120 | Hard cap on per-request timeout |
| `MaxRunsInHistory` | 50 | Finished runs kept in memory |
| `AllowedTargetHosts` | `[]` | Extra hosts allowed without acknowledgement |
| `CorsOrigins` | `["http://localhost:5173"]` | Where the UI is served from (add your GitHub Pages URL) |

`localhost` targets are tried on both `::1` and `127.0.0.1`, so a dev server that listens on IPv4 only is still reachable on machines where `localhost` resolves to IPv6 first.

Targets that aren't localhost or a private network address need `"acknowledgeExternalTarget": true`, which confirms you own the host or are authorized to test it.

In Docker, set these through environment variables, e.g. `-e LoadTester__CorsOrigins__0=https://you.github.io`.
