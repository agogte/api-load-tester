# API Load Tester: Plan

A self-hosted web app for load testing HTTP APIs. You set up a test in the UI (target route, params, body, auth, rate, duration), start it, watch metrics update live, then look over or export the results.

---

## 1. Goals and non-goals

**Goals**
- Configure an HTTP request entirely from the UI: method, URL, path/query params, headers, body, auth.
- Run it at a **fixed request rate** (req/s) for a **fixed duration**, with an optional ramp-up.
- Show live metrics while it runs: throughput, latency percentiles, error rate, status codes.
- Save test configs, keep run history, compare runs, export results.

**Non-goals (v1)**
- Distributed or multi-node load generation. Single machine only; the architecture should leave room to add it.
- Browser or UI-level testing (no headless browsers).
- Protocols other than HTTP/1.1 and HTTP/2 (no gRPC or WebSocket load in v1).

---

## 2. Tech stack

| Layer | Choice | Why |
|---|---|---|
| Backend | **.NET 10**, ASP.NET Core Minimal APIs | Fast, good async I/O, strong HTTP client |
| Load engine | `SocketsHttpHandler` + `HttpClient`, `System.Threading.Channels`, `PeriodicTimer` | Connection pooling with tunable limits, no third-party dependency |
| Latency stats | **HdrHistogram** (`HdrHistogram` NuGet) | Accurate percentiles with fixed memory |
| Live updates | **SignalR** | Built in, handles reconnects, typed hubs |
| Persistence | **EF Core + SQLite** | No setup; can switch to Postgres later |
| Frontend | **React + TypeScript + Vite** | Fast dev loop |
| UI kit | Tailwind + shadcn/ui | Clean defaults |
| Charts | Recharts (or uPlot if Recharts slows down at high point counts) | Live time series |
| Code editor | Monaco | JSON body editing with validation |
| Client state | TanStack Query (server data) + Zustand (form and run state) | |
| Tests | xUnit + `WebApplicationFactory`, Vitest + Playwright | |

---

## 3. Architecture

```
┌──────────────────────── React UI ─────────────────────────┐
│ Request builder │ Load profile │ Auth │ Live dashboard    │
└───────┬───────────────────────────────────────▲───────────┘
        │ REST (configs, runs)                  │ SignalR (metrics @ 1 Hz)
┌───────▼───────────────────────────────────────┴───────────┐
│                ASP.NET Core (.NET 10)                     │
│  ┌─────────────┐  ┌──────────────┐  ┌──────────────────┐  │
│  │ API layer   │  │ RunManager   │  │ MetricsHub       │  │
│  │ (Minimal)   │─▶│ (singleton)  │─▶│ (SignalR)        │  │
│  └─────────────┘  └──────┬───────┘  └──────────────────┘  │
│                          │ starts/stops                   │
│                   ┌──────▼───────┐   ┌────────────────┐   │
│                   │ LoadEngine   │──▶│ MetricsAgg     │   │
│                   │ (per run)    │   │ (HdrHistogram) │   │
│                   └──────┬───────┘   └───────┬────────┘   │
│                          │ HTTP              │ snapshots  │
│                          ▼                   ▼            │
│                    Target API         SQLite (EF Core)    │
└───────────────────────────────────────────────────────────┘
```

### Solution layout

```
api-load-tester/
├── backend/
│   ├── LoadTester.sln
│   ├── src/
│   │   ├── LoadTester.Api/          # Minimal API endpoints, SignalR hub, DI, Program.cs
│   │   ├── LoadTester.Engine/       # Scheduler, workers, request builder, auth providers
│   │   ├── LoadTester.Metrics/      # Histogram aggregation, snapshots, summaries
│   │   └── LoadTester.Data/         # EF Core DbContext, entities, migrations
│   └── tests/
│       ├── LoadTester.Engine.Tests/
│       └── LoadTester.Api.Tests/    # integration tests against an in-process mock target
├── frontend/
│   └── src/
│       ├── features/request-builder/
│       ├── features/load-profile/
│       ├── features/auth/
│       ├── features/dashboard/
│       ├── features/history/
│       └── lib/ (api client, signalr client, types)
└── PLAN.md
```

---

## 4. UI

### 4.1 Test builder (main screen)

**Request**
- Method dropdown (GET, POST, PUT, PATCH, DELETE, HEAD, OPTIONS)
- URL field; `{{var}}` placeholders become path param rows automatically
- Tabs:
  - **Params**: key/value table for query params, each with an enable toggle
  - **Headers**: key/value table, with presets (Content-Type, Accept, ...)
  - **Body**: none / JSON (Monaco) / form-urlencoded / raw text
  - **Auth**: see 4.2
- **"Send once"** button: fires a single request and shows status, headers, body and timing, so you can check the config before loading the server

**Load profile**
- Target rate (req/s)
- Duration (seconds, minutes)
- Ramp-up time (optional, linear from 0 to the target)
- Max concurrency (in-flight cap, default 1000)
- Request timeout (default 30s)
- Advanced: HTTP version (1.1 or 2), max connections per server, follow redirects, ignore TLS errors (marked as dev-only)

**Dynamic values** (v1.1): template functions in the URL, headers and body: `{{$uuid}}`, `{{$randomInt 1 100}}`, `{{$timestamp}}`, and `{{csv.column}}` from an uploaded CSV, read round-robin.

### 4.2 Auth options

| Type | Fields | Behavior |
|---|---|---|
| None | | |
| API key | name, value, location (header or query) | Added to every request |
| Bearer token | token | `Authorization: Bearer …` |
| Basic | username, password | Base64 header |
| OAuth2 client credentials | token URL, client id, secret, scope | Gets a token before the run, refreshes it before expiry, shares it across workers |
| Custom headers | free-form | For anything else |

Secrets are encrypted at rest with **ASP.NET Core Data Protection** and masked in the UI and in exports.

### 4.3 Live dashboard (during a run)
- Top stat cards: elapsed / remaining, current RPS vs target, p50 / p95 / p99, error %, in-flight count
- Charts updated each second:
  - Requests/s over time (achieved vs target)
  - Latency over time (p50, p95, p99 lines)
  - Status codes over time (stacked: 2xx, 3xx, 4xx, 5xx, errors)
- Error breakdown table: timeouts, connection refused, DNS, TLS, by status code, with sample messages
- **Stop** button (graceful: stop sending, wait for in-flight requests until timeout)
- Warning banner when achieved RPS falls behind target (the client is saturated, not the server)

### 4.4 History and results
- List of past runs: name, target, rate, duration, p95, error %, date
- Run detail page: final summary, full charts, latency histogram, percentile table (p50/75/90/95/99/99.9/max)
- Compare 2 runs side by side
- Export: JSON (full), CSV (per-second time series), copy config as a cURL command
- Saved configs ("collections"): save, load, duplicate, delete

---

## 5. Load engine design (the core)

### 5.1 Open-loop scheduling
The engine sends requests on a **fixed schedule** whether earlier responses have returned or not (open model). This avoids **coordinated omission**: a slow server must not cause fewer requests to be sent, because that hides real latency.

- A scheduler computes the intended send time of request *n*: `t_n = start + n / rate` (adjusted during ramp-up).
- It writes "tickets" into a bounded `Channel<Ticket>` at those times. A tight loop uses `Stopwatch` timestamps plus `Task.Delay` / `SpinWait` for sub-millisecond accuracy at high rates, sending in batches per ~1 ms tick.
- A pool of async workers reads tickets and sends requests. Latency is measured **from the intended send time**, not the actual one, so scheduling delays show up in the numbers.
- If in-flight requests reach `maxConcurrency`, extra tickets are **counted as dropped** and reported, not queued without limit.

### 5.2 HTTP client setup
- One `SocketsHttpHandler` per run:
  - `PooledConnectionLifetime`, `MaxConnectionsPerServer` (configurable), `EnableMultipleHttp2Connections = true`
  - `AutomaticDecompression = All`
  - Optional `SslOptions.RemoteCertificateValidationCallback` for the "ignore TLS" toggle
- The request template is built once; for each request only the templated parts (dynamic values, OAuth token) are filled in.
- Response bodies are read and thrown away (`ResponseHeadersRead`, then drain the stream) so connections get reused. Byte counts are recorded.

### 5.3 Metrics collection
- Each worker records `(latencyMicros, statusCode | errorKind, bytes)`.
- Recording uses a **per-second bucket**: a `Recorder` from HdrHistogram (lock-free, interval-swappable) plus atomic counters for status classes and errors.
- A 1 Hz `PeriodicTimer` swaps the interval histogram, builds a `MetricsSnapshot`, adds it to the cumulative histogram, then:
  - pushes it to SignalR group `run-{id}`
  - buffers it for storage (written in batches)
- At the end of the run: final summary plus the encoded cumulative histogram are saved.

### 5.4 Run lifecycle
`Pending → (Warmup/Ramp) → Running → Stopping → Completed | Cancelled | Failed`

- `RunManager` (singleton) holds active runs keyed by id, each with its own `CancellationTokenSource`.
- v1: **one active run at a time** (simpler, and the numbers are reliable). Returns `409` if one is already running.
- Runs as an `IHostedService`-style background task, not tied to the HTTP request.

### 5.5 Safety guardrails
- Hard caps from config: max RPS (e.g. 20k), max duration (e.g. 1h), max concurrency.
- Optional **target allowlist** (`appsettings.json`: allowed hosts/CIDRs). Default is localhost plus private ranges; anything else needs explicit opt-in in the UI ("I own or am authorized to test this host").
- Server binds to `localhost` by default.

---

## 6. Backend API

### REST
| Method | Route | Purpose |
|---|---|---|
| POST | `/api/requests/preview` | Send one request ("Send once") |
| GET/POST | `/api/configs` | List / create saved configs |
| GET/PUT/DELETE | `/api/configs/{id}` | Read / update / delete config |
| POST | `/api/runs` | Start a run (body = full config or `configId`) |
| GET | `/api/runs` | Run history (paged) |
| GET | `/api/runs/{id}` | Run detail plus summary |
| GET | `/api/runs/{id}/timeseries` | Per-second snapshots |
| POST | `/api/runs/{id}/stop` | Graceful stop |
| GET | `/api/runs/{id}/export?format=json\|csv` | Export |
| GET | `/api/runs/active` | Currently running test, if any |

### SignalR hub: `/hubs/metrics`
- Client → `JoinRun(runId)` / `LeaveRun(runId)`
- Server → `Snapshot(MetricsSnapshot)`, `StatusChanged(runId, status)`, `RunCompleted(RunSummary)`

### Core contracts (C#)
```csharp
record RequestSpec(
    string Method, string Url,
    List<KeyValue> QueryParams, List<KeyValue> Headers,
    BodySpec? Body, AuthSpec Auth);

record LoadProfile(
    int RatePerSecond, TimeSpan Duration, TimeSpan RampUp,
    int MaxConcurrency, TimeSpan Timeout,
    HttpVersionPref HttpVersion, int MaxConnectionsPerServer,
    bool FollowRedirects, bool IgnoreTlsErrors);

record MetricsSnapshot(
    Guid RunId, int Second,
    long Sent, long Completed, long Dropped, int InFlight,
    double P50Ms, double P90Ms, double P95Ms, double P99Ms, double MaxMs,
    Dictionary<string, long> StatusCounts,   // "2xx","4xx","500",...
    Dictionary<string, long> ErrorCounts,    // "Timeout","ConnRefused",...
    long BytesReceived);
```

`AuthSpec` is a polymorphic type (`[JsonPolymorphic]` with a `type` field): `None | ApiKey | Bearer | Basic | OAuth2ClientCredentials | CustomHeaders`. Each type maps to an `IAuthProvider` with `ValueTask ApplyAsync(HttpRequestMessage, CancellationToken)`.

---

## 7. Data model (SQLite)

- **TestConfig**: Id, Name, RequestSpecJson, LoadProfileJson, EncryptedSecrets, CreatedAt, UpdatedAt
- **Run**: Id, ConfigId?, ConfigSnapshotJson (exact config used), Status, StartedAt, EndedAt, SummaryJson, HistogramBlob
- **RunSnapshot**: RunId, Second, payload columns (or JSON); indexed on (RunId, Second)

---

## 8. Milestones

**M0: Scaffolding (½ day)**
- `dotnet new` solution and projects, Vite React app, Vite dev proxy to the backend, CORS for dev, lint/format, README.

**M1: Engine MVP, no UI (1–2 days)**
- RequestSpec → HttpRequestMessage builder
- Open-loop scheduler + workers + HdrHistogram metrics
- Console or integration test against an in-process Kestrel mock target, checking that achieved RPS is within ±2% of target at 1k/5k rps

**M2: API + live streaming (1 day)**
- RunManager, REST endpoints, SignalR hub, stop/cancel, guardrails

**M3: UI builder + dashboard (2–3 days)**
- Request builder (params, headers, body, Send once)
- Load profile form, auth tab (None / API key / Bearer / Basic)
- Live dashboard with charts and stat cards

**M4: Persistence + history (1–2 days)**
- EF Core + SQLite, saved configs, run history, run detail, export JSON/CSV

**M5: Polish (1–2 days)**
- OAuth2 client credentials, secret encryption, ramp-up, compare runs, cURL export, dark mode, error states

**v1.1+ ideas**
- Dynamic values and CSV data feeding
- Response assertions (status == 200, JSON path checks, latency SLO thresholds → pass/fail)
- Multi-step scenarios (login → use token → call endpoint)
- Step / spike load profiles
- Distributed workers (agents connect to the controller over gRPC; results merged as histograms)
- CLI runner for CI (`loadtester run config.json --fail-on p95>300ms`)
- Docker image (single container serving the API and static UI)

---

## 9. Testing strategy
- **Unit**: request builder (params encoding, templating), auth providers, scheduler timing math, snapshot aggregation.
- **Integration**: start a mock target with `WebApplicationFactory` / Kestrel that has configurable latency and error injection; check RPS accuracy, latency measurement, timeouts, graceful stop, dropped-request accounting.
- **Frontend**: Vitest for form logic and validation; Playwright e2e: build a request → Send once → start a short run → see live charts → result appears in history.
- **Self-benchmark**: document the maximum stable RPS of the engine on a dev machine so users know the tool's own limit.

---

## 10. Risks and mitigations
| Risk | Mitigation |
|---|---|
| Client becomes the bottleneck at high RPS | Open-loop design + "behind target" warning + dropped counter; tune `MaxConnectionsPerServer`; document limits |
| Coordinated omission skews latency | Measure from intended send time |
| Port exhaustion / TIME_WAIT | Connection pooling and reuse; HTTP/2 option; drain bodies |
| Timer accuracy on Windows/macOS | Stopwatch-based scheduling with batched dispatch per tick, not one timer per request |
| Misuse against third-party hosts | Allowlist, explicit authorization checkbox, localhost bind by default |
| Secrets leaking into exports/logs | Encrypt at rest, mask on output, never log auth headers |
