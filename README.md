# API Load Tester

![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-14-239120?logo=csharp&logoColor=white)
![ASP.NET Core](https://img.shields.io/badge/ASP.NET_Core-Web_API-512BD4?logo=dotnet&logoColor=white)
![Swagger](https://img.shields.io/badge/Swagger-OpenAPI-85EA2D?logo=swagger&logoColor=black)
![SignalR](https://img.shields.io/badge/SignalR-live_metrics-0078D4)
![Docker](https://img.shields.io/badge/Docker-ready-2496ED?logo=docker&logoColor=white)
![xUnit](https://img.shields.io/badge/tests-34_passing-brightgreen?logo=xunit)
![Status](https://img.shields.io/badge/status-in_development-orange)

**[English](#english) · [Français](#français)**

---

## English

A self-hosted tool for load testing HTTP APIs. Describe a request (route, params, body, auth), choose a rate and a duration, watch live metrics, then download a report.

### Features
- **Requests:** any method, URL with `{{path}}` params, query params, headers, and JSON, form or raw bodies
- **Auth:** API key (header or query), bearer token, basic, or OAuth2 client credentials (the token is fetched once and refreshed automatically)
- **Load profile:** requests per second, duration, linear ramp-up, max concurrency, timeout, HTTP/1.1 or HTTP/2
- **Accurate numbers:** requests go out on a fixed schedule, and latency is measured from the scheduled send time, so a slow server can't hide its real latency
- **Live metrics:** per-second throughput, p50/p95/p99 latency, status codes and errors, over REST or SignalR
- **Reports:** download a finished run as a self-contained HTML page with charts, or as JSON or CSV
- **Safety:** hard limits on rate and duration, secrets masked in every output, and explicit confirmation required before targeting a public host
- **Send once:** fire a single request and inspect the full response before running a test

### Quick start

```bash
cd backend
dotnet run --project src/LoadTester.Api --launch-profile http
```

Open **http://localhost:5080/swagger** and try `POST /api/runs`:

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

### Architecture

`Controller → Orchestrator → Service → Client`

| Layer | Job |
|---|---|
| Controllers | HTTP only: routes, status codes, file downloads |
| Orchestrators | Validate input and coordinate services for each use case |
| Services | Business logic: request building, auth, guardrails, load engine, reports |
| Clients | The only layer that calls external APIs (`SendAsync`, `GetAsync<T>`, `PostFormAsync`, `GetFromBodyAsync<T>`, …) |

There's no database: runs are kept in memory until the process restarts. Download a report to keep the results.

See [backend/README.md](backend/README.md) for configuration and engine details, [DESIGN.md](DESIGN.md) for design tradeoffs and engineering decisions, and [PLAN.md](PLAN.md) for the roadmap.

### Roadmap
- [x] Backend API with Swagger
- [x] Report download (HTML, JSON, CSV)
- [x] Docker image
- [ ] React UI (planned for GitHub Pages)
- [ ] Dynamic values and CSV data feeding
- [ ] Response assertions and pass/fail thresholds

> **Use responsibly:** only load test systems you own or are authorized to test.

---

## Français

Un outil auto-hébergé pour tester la charge des API HTTP. Décrivez une requête (route, paramètres, corps, authentification), choisissez un débit et une durée, suivez les métriques en direct, puis téléchargez un rapport.

### Fonctionnalités
- **Requêtes :** toutes les méthodes, URL avec paramètres de chemin `{{path}}`, paramètres de requête, en-têtes, et corps JSON, formulaire ou brut
- **Authentification :** clé d'API (en-tête ou paramètre de requête), jeton Bearer, Basic, ou OAuth2 client credentials (le jeton est obtenu une seule fois puis renouvelé automatiquement)
- **Profil de charge :** requêtes par seconde, durée, montée en charge linéaire, concurrence maximale, délai d'expiration, HTTP/1.1 ou HTTP/2
- **Mesures fiables :** les requêtes partent selon un calendrier fixe et la latence est mesurée depuis l'heure d'envoi prévue, si bien qu'un serveur lent ne peut pas masquer sa latence réelle
- **Métriques en direct :** débit par seconde, latence p50/p95/p99, codes de statut et erreurs, via REST ou SignalR
- **Rapports :** téléchargez un test terminé sous forme de page HTML autonome avec graphiques, ou en JSON ou CSV
- **Sécurité :** limites strictes de débit et de durée, secrets masqués dans toutes les sorties, et confirmation explicite exigée avant de cibler un hôte public
- **Envoi unique :** envoyez une seule requête et examinez la réponse complète avant de lancer un test

### Démarrage rapide

```bash
cd backend
dotnet run --project src/LoadTester.Api --launch-profile http
```

Ouvrez **http://localhost:5080/swagger** et essayez `POST /api/runs` :

```json
{
  "name": "Health check",
  "request": { "method": "GET", "url": "http://localhost:5080/health" },
  "load": { "ratePerSecond": 200, "durationSeconds": 10, "rampUpSeconds": 2 }
}
```

Appelez ensuite `GET /api/runs/{id}` pour suivre le test et `GET /api/runs/{id}/report` pour télécharger le rapport.

**Avec Docker :**

```bash
cd backend
docker build -t api-load-tester .
docker run -p 8080:8080 api-load-tester
```

**Tests :**

```bash
cd backend
dotnet test LoadTester.slnx
```

### Architecture

`Controller → Orchestrator → Service → Client`

| Couche | Rôle |
|---|---|
| Controllers | HTTP uniquement : routes, codes de statut, téléchargements de fichiers |
| Orchestrators | Valident les entrées et coordonnent les services pour chaque cas d'usage |
| Services | Logique métier : construction des requêtes, authentification, garde-fous, moteur de charge, rapports |
| Clients | Seule couche qui appelle des API externes (`SendAsync`, `GetAsync<T>`, `PostFormAsync`, `GetFromBodyAsync<T>`, …) |

Il n'y a pas de base de données : les tests sont conservés en mémoire jusqu'au redémarrage du processus. Téléchargez un rapport pour garder les résultats.

Voir [backend/README.md](backend/README.md) pour la configuration et le fonctionnement du moteur, [DESIGN.md](DESIGN.md) pour les compromis de conception et les choix techniques, et [PLAN.md](PLAN.md) pour la feuille de route (documents en anglais).

### Feuille de route
- [x] API backend avec Swagger
- [x] Téléchargement des rapports (HTML, JSON, CSV)
- [x] Image Docker
- [ ] Interface React (prévue sur GitHub Pages)
- [ ] Valeurs dynamiques et alimentation par fichier CSV
- [ ] Assertions sur les réponses et seuils de réussite/échec

> **Utilisez cet outil de façon responsable :** ne testez que des systèmes qui vous appartiennent ou que vous êtes autorisé à tester.
