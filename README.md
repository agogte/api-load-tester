# API Load Tester

![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-14-239120?logo=csharp&logoColor=white)
![ASP.NET Core](https://img.shields.io/badge/ASP.NET_Core-Web_API-512BD4?logo=dotnet&logoColor=white)
![Swagger](https://img.shields.io/badge/Swagger-OpenAPI-85EA2D?logo=swagger&logoColor=black)
![SignalR](https://img.shields.io/badge/SignalR-live_metrics-0078D4)
![React](https://img.shields.io/badge/React-19-149ECA?logo=react&logoColor=white)
![TypeScript](https://img.shields.io/badge/TypeScript-7-3178C6?logo=typescript&logoColor=white)
![Vite](https://img.shields.io/badge/Vite-8-646CFF?logo=vite&logoColor=white)
![Docker](https://img.shields.io/badge/Docker_Compose-ready-2496ED?logo=docker&logoColor=white)
![xUnit](https://img.shields.io/badge/tests-35_passing-brightgreen?logo=xunit)
![Status](https://img.shields.io/badge/status-in_development-orange)

**English** · [Français](README.fr.md)

A self-hosted tool for load testing HTTP APIs. Describe a request (route, params, body, auth), choose a rate and a duration, watch live metrics, then download a report.

![Run dashboard: a 40-second ramp to 300 req/s with live throughput, latency percentiles, status codes and errors](docs/screenshots/run-dashboard.png)

## Features
- **Requests:** any method, URL with `{{path}}` params, query params, headers, and JSON, form or raw bodies
- **Auth:** API key (header or query), bearer token, basic, or OAuth2 client credentials (the token is fetched once and refreshed automatically)
- **Load profile:** requests per second, duration, linear ramp-up, max concurrency, timeout, HTTP/1.1 or HTTP/2
- **Accurate numbers:** requests go out on a fixed schedule, and latency is measured from the scheduled send time, so a slow server can't hide its real latency
- **Live metrics:** per-second throughput, p50/p95/p99 latency, status codes and errors, over REST or SignalR
- **Reports:** download a finished run as a self-contained HTML page with charts, or as JSON or CSV
- **Safety:** hard limits on rate and duration, secrets masked in every output, and explicit confirmation required before targeting a public host
- **Send once:** fire a single request and inspect the full response before running a test

## Screenshots

<table>
  <tr>
    <td width="50%"><img src="docs/screenshots/editor.png" alt="Request editor"><br><sub><b>Editor:</b> method, URL, params, headers, body and auth, with the load profile below</sub></td>
    <td width="50%"><img src="docs/screenshots/preview.png" alt="Send once preview"><br><sub><b>Send once:</b> fire a single request and inspect the response before a test</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/screenshots/history.png" alt="Run history sheet"><br><sub><b>History:</b> recent runs with p95 and success rate at a glance</sub></td>
    <td width="50%"><img src="docs/screenshots/report.png" alt="HTML report"><br><sub><b>Report:</b> a self-contained HTML file with charts, percentiles, errors and the masked config</sub></td>
  </tr>
</table>

## Run everything with Docker Compose

```bash
docker compose up --build
```

- UI: **http://localhost:3000**
- API and Swagger: **http://localhost:8080/swagger**

The UI's nginx proxies `/api`, `/hubs` and `/health` to the API, so there's no CORS setup and no backend URL to configure. To test a service running on your own machine, use `http://host.docker.internal:<port>` as the target: inside the stack, `localhost` is the API container.

## Quick start

```bash
cd backend
dotnet run --project src/LoadTester.Api --launch-profile http
```

Then start the UI in a second terminal:

```bash
cd frontend
npm install
npm run dev
```

Open **http://localhost:5173**, or use the API directly at **http://localhost:5080/swagger** with `POST /api/runs`:

```json
{
  "name": "Health check",
  "request": { "method": "GET", "url": "http://localhost:5080/health" },
  "load": { "ratePerSecond": 200, "durationSeconds": 10, "rampUpSeconds": 2 }
}
```

Then call `GET /api/runs/{id}` to follow the run and `GET /api/runs/{id}/report` to download the report.

**With Docker:**

```bash
cd backend
docker build -t api-load-tester .
docker run -p 8080:8080 api-load-tester
```

**Tests:**

```bash
cd backend
dotnet test LoadTester.slnx
```

## Architecture

`Controller → Orchestrator → Service → Client`

| Layer | Job |
|---|---|
| Controllers | HTTP only: routes, status codes, file downloads |
| Orchestrators | Validate input and coordinate services for each use case |
| Services | Business logic: request building, auth, guardrails, load engine, reports |
| Clients | The only layer that calls external APIs (`SendAsync`, `GetAsync<T>`, `PostFormAsync`, `GetFromBodyAsync<T>`, …) |

There's no database: runs are kept in memory until the process restarts. Download a report to keep the results.

See [backend/README.md](backend/README.md) for configuration and engine details, [frontend/DESIGN_SYSTEM.md](frontend/DESIGN_SYSTEM.md) for the UI's tokens and motion spec, [DESIGN.md](DESIGN.md) for design tradeoffs and engineering decisions, and [PLAN.md](PLAN.md) for the roadmap.

## Roadmap
- [x] Backend API with Swagger
- [x] Report download (HTML, JSON, CSV)
- [x] Docker images and Docker Compose
- [x] React UI with live charts
- [ ] Deploy the UI to GitHub Pages
- [ ] Dynamic values and CSV data feeding
- [ ] Response assertions and pass/fail thresholds

> **Use responsibly:** only load test systems you own or are authorized to test.
