# Design: tradeoffs and engineering decisions

This document records *why* the backend, the web UI and the Docker setup are built the way they are: what was chosen, what was given up, and where the limits are. [PLAN.md](PLAN.md) has the original plan; the [last section](#changes-from-the-original-plan) lists where the build differs from it.

---

## 1. Platform: .NET 10 / ASP.NET Core

**Chosen:** ASP.NET Core Web API on .NET 10 (LTS).

**Why:**
- `SocketsHttpHandler` gives fine control over connection pooling, HTTP/2, TLS and timeouts without third-party libraries.
- async/await on the thread pool handles thousands of concurrent requests with few threads.
- Swagger, SignalR, ProblemDetails and health checks are built in or one package away.
- LTS release, supported until November 2028.

**Given up:**
- Go or Rust would use less memory per in-flight request and have no GC pauses, which matters at very high rates.
- Dedicated tools such as k6, Gatling or wrk have more features. This project trades that for a simple REST/UI-driven workflow and a codebase small enough to understand completely.

**Mitigations:** server GC and concurrent GC are on (`ServerGarbageCollection`, `ConcurrentGarbageCollection`), and the hot path avoids allocations where it's cheap to (pooled buffers, pre-built request templates).

---

## 2. Layering: Controller → Orchestrator → Service → Client

| Layer | Owns | Must not |
|---|---|---|
| **Controller** | Routing, status codes, file results | Contain logic or call services directly |
| **Orchestrator** | One use case: validate, build, coordinate services, map to DTOs | Talk to HTTP or external systems |
| **Service** | One piece of business logic (request building, auth, guardrails, engine, reports, run registry) | Know about controllers or HTTP responses |
| **Client** | All outbound HTTP | Contain business rules |

**Why orchestrators as a separate layer:** starting a run involves four services (guardrails → request builder → auth → load engine). Putting that sequence in a controller mixes HTTP with workflow; putting it in a "god service" makes every service depend on every other. Orchestrators keep services small and independently testable.

**Why no repository layer:** there's no database (see §8). The in-memory `RunRegistry` is a *service* with a narrow interface (`TryAdd`, `Get`, `List`, `Active`). If persistence is added later, a repository would sit behind it without changing the orchestrators.

**Given up:** more files and interfaces than a minimal-API app of this size strictly needs. That's accepted for predictable structure as features grow.

**Lifetimes:** orchestrators are scoped (per request). Services and the client factory are singletons because they're stateless or deliberately hold shared state (the registry).

---

## 3. The HTTP client abstraction

`IHttpApiClient` is the only way the app makes outbound HTTP calls. It has two kinds of methods:

| Method | Behavior | Used for |
|---|---|---|
| `SendAsync(request, options)` | **Never throws** for HTTP or transport failures. Returns `HttpCallResult` with status, elapsed time, bytes and a classified error (`Timeout`, `ConnectionRefused`, `HostNotFound`, `TlsError`, …) | Load traffic and preview |
| `GetAsync<T>`, `PostJsonAsync`, `PostFormAsync`, `GetFromBodyAsync<T>` | **Throw** `ApiClientException` on failure and deserialize JSON | Ordinary calls such as OAuth token endpoints |

**Why two styles:** in a load test a failure is *data*. Throwing and catching exceptions thousands of times per second is slow and makes the hot path awkward. For ordinary calls, a failure means the operation can't continue, so an exception is the right signal.

**Why a factory with one client per run, not `IHttpClientFactory`:**
- Each run needs its own handler settings: HTTP version, max connections per server, redirects, and TLS validation. `IHttpClientFactory` configures handlers per *named client* at startup, not per request.
- An isolated connection pool means one run's connections never affect another's, and the pool is disposed when the run ends.
- `IHttpClientFactory` mainly solves DNS staleness and socket exhaustion for long-lived clients. A per-run client with `PooledConnectionLifetime = 5 min` covers both.

**Timeouts** use a linked `CancellationTokenSource` instead of `HttpClient.Timeout`, so the client can tell a *timeout* (counted as an error) from a *user cancellation* (a stopped run).

**Localhost resolves to both stacks.** On macOS, and on some Linux setups, `localhost` resolves only to `::1`. A target that listens on `127.0.0.1` alone (common for Python and Node dev servers) then refused every connection, even though a browser or curl reaches it fine, because they quietly fall back to IPv4. The handler's `ConnectCallback` treats `localhost` and `*.localhost` as `[::1, 127.0.0.1]` and tries each in order. Other hosts resolve through DNS and also try every address. A regression test starts an IPv4-only server and calls it through `localhost`.

**Response bodies** are read in full and thrown away (with a pooled buffer), so connections go back to the pool and byte counts are accurate. Only preview keeps the body, capped at 64 KB.

---

## 4. Load model: open-loop scheduling

**Chosen:** an **open-loop** model. Request *k* is due at a fixed time computed from the rate and ramp-up, whether or not earlier responses have returned.

**Rejected:** closed-loop (N virtual users, each sending its next request when the previous one returns). When the server slows down, a closed-loop tester automatically sends *less*, which hides exactly the latency you're trying to measure. This effect is called **coordinated omission**.

**Consequences:**
- **Latency is measured from the scheduled send time**, not the actual one. If the client falls behind, that delay counts in the results instead of disappearing.
- **Max concurrency caps in-flight requests.** When the cap is reached, newly due requests are **dropped and counted**, not queued. An unbounded queue would grow without limit against a stalled server and eventually exhaust memory. A non-zero `dropped` count is an explicit sign that the client, not the server, is the bottleneck.
- **Ramp-up** is linear: the rate goes from 0 to the target over `rampUpSeconds`. The schedule is computed in closed form (`CountAt(t)` and its inverse `TimeOf(k)`), so there's no drift from accumulating floating-point increments, and the total request count is exact.

**Given up:** open-loop can't model "user think time" or session flows (log in → browse → check out). Those are planned as a separate scenario feature.

---

## 5. Scheduler and dispatch

**Chosen:** one loop that wakes about every millisecond (`Task.Delay(1)`), computes how many requests are now due, and dispatches all of them in a batch. Each request runs as its own task on the thread pool.

**Alternatives considered:**

| Option | Why not |
|---|---|
| One timer per request | Thousands of timers per second; timer accuracy is ~1 ms on macOS and ~15 ms on Windows anyway |
| `PeriodicTimer` at the request interval | Can't fire faster than the OS timer resolution, so it caps the rate at around 1,000 req/s |
| Busy-spin loop | Accurate, but burns a whole CPU core that the requests themselves need |
| Channel + fixed worker pool | Adds a queue (the thing open-loop avoids) and a pool size that needs tuning. Thread-pool tasks scale on their own |

**Tradeoff:** batching means requests due within the same ~1 ms tick go out together. That's micro-burstiness, which doesn't matter for HTTP services but is worth knowing. On Windows, with ~15 ms timer resolution, batches are larger but the totals and per-request latency accounting stay correct, because latency is always measured from the computed due time.

**End of run:** when the duration ends, the scheduler sends any requests still due from the last tick (so the total is exact), then **drains**: it waits for in-flight requests up to `timeout + 2 s`, then aborts whatever is left, which is counted as `Cancelled`.

**Stopping** is graceful: no new requests go out, and in-flight ones finish.

---

## 6. Metrics: a custom lock-free histogram

**Chosen:** a custom HDR-style **log-linear histogram** (`LatencyHistogram`):
- Values in microseconds, 2,048 linear buckets, then 1,024 buckets for each power of two, covering 0 µs to about 35 minutes.
- Relative error **under 0.1%**, in fixed memory (about 22.5k counters, roughly 180 KB per histogram).
- Recording is **lock-free**: one `Interlocked.Increment` on a bucket plus compare-and-swap updates for min and max.

**Why not the `HdrHistogram` NuGet package:** it would have worked. A custom histogram of about 100 lines removes a dependency, keeps the recording path transparent, and is directly unit-tested. If more features are needed later (merging across nodes, the standard encoding format), switching to the package is a contained change.

**Why not store raw samples:** 20k req/s for an hour is 72 million values. Sorting that for percentiles costs too much memory and time.

**Per-second windows:** each run keeps a *current-second* window and a *cumulative* window, and every result is recorded in both. Once a second, the current window is swapped out atomically (`Interlocked.Exchange`) and turned into a `MetricsSnapshot`.
- *Accepted race:* a request finishing exactly at the swap can land in the old window after it has been read. It's still counted in the cumulative totals, so only that one second's numbers can be off, by at most a handful of requests.
- The target rate shown for second *n* is the scheduled rate at its midpoint (*n* − 0.5 s), so ramp-up charts line up with what was actually sent.

**Success definition:** 2xx and 3xx are successes. 4xx, 5xx and transport errors are failures. Error *samples* (kind + message + count) are capped at 25 distinct entries, so a flood of unique messages can't use up memory.

---

## 7. Live updates: SignalR plus REST

Both are offered:
- **SignalR** (`/hubs/runs`): push-based. Clients join a run's group and receive `Snapshot` messages each second. `StatusChanged` and `RunCompleted` go to all clients.
- **REST polling** (`GET /api/runs/{id}`, `GET /api/runs/{id}/timeseries?fromSecond=n`): works from Swagger, curl and CI scripts.

**Why both:** SignalR is better for the UI. REST is easier to script and test and doesn't depend on WebSockets, which some proxies and free hosting tiers handle badly.

**Isolation:** notification failures are caught and logged. A broken client connection must never fail a run.

---

## 8. State: in memory, one active run

**Chosen:** no database. Runs live in a singleton `RunRegistry` (the last 50 by default). **Only one run can be active at a time** (`409 Conflict` otherwise).

**Why:**
- The goal is "run a test, read the results, download a report." The report *is* the durable artifact.
- No schema, migrations or storage to provision, which fits free hosting.
- One active run keeps results trustworthy: two runs on one machine compete for CPU, sockets and bandwidth, and both sets of numbers become meaningless.

**Given up:**
- Restarting the process loses history. Download reports to keep them.
- **The app can't scale out:** state lives in one process, so running two instances behind a load balancer would split runs between them. That's acceptable for a single-node tool, and the place to change if distributed workers are added.

---

## 9. Request modeling

- **Flat `AuthSpec`** (a `type` field plus optional fields) instead of a polymorphic type hierarchy. A single flat shape is easier to read in Swagger, to bind to a UI form, and to send from curl. The cost is that irrelevant fields are allowed and ignored, and validation is per type in `RequestBuilderService`.
- **`RequestTemplate`:** `HttpRequestMessage` can't be re-sent, so the request is validated and pre-built **once** (final URI, header list, body bytes, content type), and each send only creates a lightweight message from those parts. Path params are URL-escaped and query params are appended to any query already in the URL.
- **Validation collects every error** (method, URL, path params, JSON body, auth fields) and returns them in one `400 ValidationProblemDetails`, not one at a time.
- **Content-Type** comes from the body type. A `Content-Type` row in the headers list is ignored, so the header and the body can't disagree.

---

## 10. Authentication

- **Static auth** (API key, bearer, basic) is built into the template once. Nothing happens per request.
- **OAuth2 client credentials:**
  - The first token is fetched **before** the run starts, so bad credentials return a `400` immediately instead of thousands of failed requests.
  - One token is shared by all requests and refreshed 30 s before it expires. A `SemaphoreSlim` with a double check ensures only one refresh happens at a time, and no request waits unless the token is actually due for refresh.
  - A failed refresh mid-run is recorded as an `AuthError` failure. The run keeps going.

---

## 11. Safety guardrails

A load tester can easily be pointed at other people's servers, so there are guardrails:

| Guardrail | Detail |
|---|---|
| Hard limits | Rate, duration, concurrency and timeout caps in configuration |
| Target check | localhost, `*.localhost`, private ranges (10/8, 172.16/12, 192.168/16, link-local, IPv6 ULA) and configured hosts are allowed. Anything else requires `acknowledgeExternalTarget: true` |
| DNS-aware | Host names are resolved, and *all* their addresses must be private to count as local |
| Secret masking | Auth values and sensitive headers (`Authorization`, `Cookie`, API key name, …) are masked in every response and report. Secrets are never logged |

**Known limits:**
- The target check is a deliberate *speed bump* against mistakes, not a security boundary. DNS can change between the check and the run (DNS rebinding), and the acknowledgement flag is self-reported.
- Secrets are kept unmasked in memory for the duration of the run, since the requests need them. There's no storage, so there's nothing to encrypt at rest.
- The API itself has **no authentication**. It's meant to run on localhost or behind a private network. Exposing it publicly without adding auth would let anyone use your server to generate traffic.

---

## 12. Errors and API contract

- Exceptions map to **ProblemDetails** in one `IExceptionHandler`: validation → 400, not found → 404, conflict → 409, anything else → 500 (logged, without internal details in the response).
- `POST /api/runs` returns **202 Accepted** with a `Location` header, because the run continues in the background.
- **Preview returns 200 even when the target fails** (timeout, connection refused, …), with `error` set. The preview *call* succeeded: it found out that the target is down. A 5xx would wrongly suggest the tester itself had failed.
- Enums are serialized as **strings** (`"Completed"`, `"OAuth2ClientCredentials"`), which are readable and safe to reorder.

---

## 13. Reports

- **HTML:** a single self-contained file with inline CSS and inline **SVG charts**, plus light and dark mode. There's no JavaScript and no CDN, so it opens offline, can be attached to an email or ticket, and still renders years from now.
- **JSON:** everything (run details, per-second time series, latency distribution buckets) for further analysis.
- **CSV:** the per-second time series, for spreadsheets.
- Charts **leave out the final partial second.** A run's last snapshot can cover a fraction of a second past the planned duration, which would draw a false cliff at the end of every chart. The totals still count those requests. The live UI does the same.
- HTTP status errors are labeled by meaning ("Rate limited", "Server error", "Client error") rather than the raw kind `HttpStatus`, and the masked request is shown as readable, wrapped JSON.
- Reports are available **only after a run finishes** (`409` while it's active), so a downloaded report is never a misleading partial snapshot.

**Given up:** the charts aren't interactive (no hover or zoom). The live UI is the place for that.

---

## 14. Testing strategy

- **Unit tests:** histogram precision and percentiles, schedule math (totals, ramp-up, the inverse function), request building and validation, private-IP detection, secret masking.
- **End-to-end tests:** `WebApplicationFactory` hosts the API in-process, and it load tests a **real Kestrel server** on a random port (`MockTarget`) with `/ok`, `/slow`, `/status/{code}`, `/echo` and an OAuth `/token` endpoint. These tests check exact request counts, achieved rate, timeouts and drops, stop and cancel, 409 on a second concurrent run, OAuth token reuse, validation, external-target blocking, preview, and report downloads.
- **Why a real socket server, not a mocked `HttpMessageHandler`:** connection pooling, timeouts and error classification only behave realistically over real sockets.
- **Timing tolerance:** rate assertions allow about ±10%. Count assertions are exact, because the schedule is deterministic.

---

## 15. Packaging and hosting

- **Docker:** a multi-stage build (SDK image → ASP.NET runtime image), around 270 MB, runs as the image's **non-root** `app` user on port 8080. There's no Docker `HEALTHCHECK` because the runtime image has no curl. Hosting platforms should probe `GET /health`.
- **GitHub Pages** serves only static files, so it can't host this API. The plan is the React UI on Pages, calling this backend hosted elsewhere (your own machine, or a container host). `CorsOrigins` is configurable for that, including through environment variables (`LoadTester__CorsOrigins__0=…`).
- **Free hosting tiers** limit CPU and bandwidth, which caps the tester's maximum rate. For serious tests, run the backend on a dedicated machine close to the target.

---

## 16. Web UI

**Chosen:** React 19, TypeScript 7 and Vite 8, with plain CSS custom properties, `motion` for springs and `@microsoft/signalr` for live data. There's no component library and no CSS framework.

**Why:**
- **The UI is small:** two views (editor and run) plus a history sheet. A component library would bring more weight and visual opinion than it saves. Around 15 hand-written primitives (`Button`, `Segmented`, `Field`, `Sheet`, `Popover`, …) cover everything.
- **Design tokens as CSS variables** give light and dark mode by swapping one block of values. [frontend/DESIGN_SYSTEM.md](frontend/DESIGN_SYSTEM.md) lists every color with its contrast ratio, the type scale, spacing, radii and the spring table.
- **Springs, not timed transitions.** Every animation is a spring (critically damped or close to it, settling within about 300 ms), so it can be interrupted and retargeted mid-flight. The history sheet follows the pointer and dismisses on a fast flick or a drag past 40% of its width. `prefers-reduced-motion` swaps movement for fades.
- **Full-width sections instead of cards on a page.** White, light gray and near-black bands follow each other, and the color change is the divider. The charts always sit on the dark band, in both themes, so they are the one part of the results that stands apart.
- **One dominant element per screen:** the headline and URL in the editor, the achieved rate at 160 px on the results.
- **One accent color, plus status.** Blue marks anything you can click and the main chart line. Red and amber appear only for failures and warnings, and success stays neutral, so a problem is the only thing on the page with its own color.
- **The main action never scrolls away.** A sticky bar holds **Start test**, **Stop** or **Report**. Because Start can be pressed far from the field that blocks it, a rejected test scrolls to the first error or to the external-target confirmation.
- **Charts are hand-drawn SVG** (monotone cubic paths, rounded axis maxima, a hover crosshair). Each line is named at its right end instead of in a legend. A chart library would be larger than the rest of the app. Each axis keeps one unit, so latency switches every tick to seconds once the axis reaches 1 s rather than mixing `750` and `1.5 s`.

**Live data:** the run view subscribes to SignalR `Snapshot` events and also polls `GET /api/runs/{id}/timeseries` every second, merging both by second. The socket gives low latency; polling covers a dropped connection or a proxy that blocks WebSockets, with no reconnection logic needed in the UI.

**State:** the request being edited is saved to `localStorage`, so a reload or a closed tab loses nothing. Secrets coming back from the API are masked (`••••••`), so "Edit & rerun" asks for them again instead of sending the mask as a real value. The run id lives in the URL (`?run=`), so a run view can be bookmarked or shared while the process is up.

**API address:** baked in at build time through `VITE_API_URL`. An empty value means "same origin", which is what Docker Compose uses. When it's unset the UI points at `http://localhost:5080`, and the address can be changed at runtime from the header. Vite builds with `base: './'`, so the same `dist/` works from any sub-path, including GitHub Pages.

**Given up:** density. The roomy layout needs more scrolling than a compact dashboard would. There's also no client-side router, global store or form library. With two views and one form, React state and a few hooks are enough.

---

## 17. Docker Compose and the same-origin proxy

**Chosen:** `docker compose up --build` starts two containers. `api` is the .NET image on port 8080. `web` is a static build served by `nginx-unprivileged` on port 3000, which also **proxies** `/api`, `/hubs` (with the WebSocket upgrade) and `/health` to `api:8080`.

**Why a proxy rather than calling the API directly:**
- The browser sees one origin, so there's **no CORS** to configure and no API address to bake into the image. The same image works on any host name or port.
- WebSockets go through the same port, so SignalR works behind one exposed port.

**Other choices:**
- Both containers run as **non-root** (`app` for the API, uid 101 for nginx), and nginx listens on 8080 inside the container because unprivileged users can't bind port 80.
- The web image is about 55 MB: a Node build stage, then only `dist/` and `nginx.conf` in the final image.
- `extra_hosts: host.docker.internal:host-gateway` lets the tester reach services running on your machine from inside the container. Inside a container `localhost` means the container itself, so a target on your host has to be addressed as `host.docker.internal`.
- The `nofile` ulimit is raised to 65,536 so high-rate runs don't run out of sockets.

**Given up:** nginx adds a hop for UI traffic. It doesn't touch load traffic, which goes straight from the API container to the target.

---

## 18. Screenshots and demo data

The screenshots in the README come from the real app, not mockups. A small local mock shop API (orders and products, bearer auth, latency that grows with load, `429` above about 220 req/s and occasional `503`s) produces realistic, imperfect data. A script runs four tests against it, and a headless Chrome script captures each screen at 2× in light mode. Because the data is real, each regeneration shows the same shapes with slightly different numbers.

---

## 19. Known limitations

- **Single node.** The tester's maximum rate is bounded by one machine's CPU, sockets and bandwidth. Watch `dropped` and the gap between achieved and target rate.
- **Client-side time counts as latency.** Because latency is measured from the scheduled time, thread-pool or GC delays in the tester appear as latency. That's intended (no hidden delays), but it means a saturated tester reports worse latency than the server really has.
- **No HTTP/3, no WebSocket or gRPC load.**
- **One active run at a time; history is lost on restart.**
- **The per-second window swap** can move a few requests between adjacent seconds (totals are unaffected).

---

## Changes from the original plan

| Plan | Built | Reason |
|---|---|---|
| EF Core + SQLite, saved configs | In-memory registry, no database | Not needed for run → report; simpler to host |
| `HdrHistogram` NuGet | Custom log-linear histogram | One less dependency; same precision |
| Four projects (Api, Engine, Metrics, Data) | One API project with layered folders, plus a test project | Smaller codebase; folders keep the layers separate. Can be split later without changing the design |
| Minimal APIs | MVC controllers | To follow the controller → orchestrator → service pattern |
| Secrets encrypted at rest | Masked on output, never stored | Nothing is stored |
| UI to be built later | React UI with live charts, shipped with the backend | A load tester is hard to use through Swagger alone |
| Docker image for the API only | Docker Compose with API and web, behind one nginx origin | One command to run everything; no CORS setup |
