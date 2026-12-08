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

[English](README.md) · **Français**

Un outil auto-hébergé pour tester la charge des API HTTP. Décrivez une requête (route, paramètres, corps, authentification), choisissez un débit et une durée, suivez les métriques en direct, puis téléchargez un rapport.

![Tableau de bord d'un test : montée à 300 req/s sur 40 secondes avec débit, percentiles de latence, codes de statut et erreurs en direct](docs/screenshots/run-dashboard.png)

## Fonctionnalités
- **Requêtes :** toutes les méthodes, URL avec paramètres de chemin `{{path}}`, paramètres de requête, en-têtes, et corps JSON, formulaire ou brut
- **Authentification :** clé d'API (en-tête ou paramètre de requête), jeton Bearer, Basic, ou OAuth2 client credentials (le jeton est obtenu une seule fois puis renouvelé automatiquement)
- **Profil de charge :** requêtes par seconde, durée, montée en charge linéaire, concurrence maximale, délai d'expiration, HTTP/1.1 ou HTTP/2
- **Mesures fiables :** les requêtes partent selon un calendrier fixe et la latence est mesurée depuis l'heure d'envoi prévue, si bien qu'un serveur lent ne peut pas masquer sa latence réelle
- **Métriques en direct :** débit par seconde, latence p50/p95/p99, codes de statut et erreurs, via REST ou SignalR
- **Rapports :** téléchargez un test terminé sous forme de page HTML autonome avec graphiques, ou en JSON ou CSV
- **Sécurité :** limites strictes de débit et de durée, secrets masqués dans toutes les sorties, et confirmation explicite exigée avant de cibler un hôte public
- **Envoi unique :** envoyez une seule requête et examinez la réponse complète avant de lancer un test

## Captures d'écran

<table>
  <tr>
    <td width="50%"><img src="docs/screenshots/editor.png" alt="Éditeur de requête"><br><sub><b>Éditeur :</b> méthode, URL, paramètres, en-têtes, corps et authentification, avec le profil de charge en dessous</sub></td>
    <td width="50%"><img src="docs/screenshots/preview.png" alt="Aperçu d'un envoi unique"><br><sub><b>Envoi unique :</b> envoyez une seule requête et inspectez la réponse avant un test</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/screenshots/history.png" alt="Historique des tests"><br><sub><b>Historique :</b> les tests récents avec p95 et taux de succès en un coup d'œil</sub></td>
    <td width="50%"><img src="docs/screenshots/report.png" alt="Rapport HTML"><br><sub><b>Rapport :</b> un fichier HTML autonome avec graphiques, percentiles, erreurs et configuration masquée</sub></td>
  </tr>
</table>

## Tout lancer avec Docker Compose

```bash
docker compose up --build
```

- Interface : **http://localhost:3000**
- API et Swagger : **http://localhost:8080/swagger**

Le nginx de l'interface relaie `/api`, `/hubs` et `/health` vers l'API : pas de CORS à configurer ni d'adresse de backend à renseigner. Pour tester un service qui tourne sur votre machine, utilisez `http://host.docker.internal:<port>` comme cible : dans la pile, `localhost` désigne le conteneur de l'API.

## Démarrage rapide

```bash
cd backend
dotnet run --project src/LoadTester.Api --launch-profile http
```

Lancez ensuite l'interface dans un second terminal :

```bash
cd frontend
npm install
npm run dev
```

Ouvrez **http://localhost:5173**, ou utilisez directement l'API sur **http://localhost:5080/swagger** avec `POST /api/runs` :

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

## Architecture

`Controller → Orchestrator → Service → Client`

| Couche | Rôle |
|---|---|
| Controllers | HTTP uniquement : routes, codes de statut, téléchargements de fichiers |
| Orchestrators | Valident les entrées et coordonnent les services pour chaque cas d'usage |
| Services | Logique métier : construction des requêtes, authentification, garde-fous, moteur de charge, rapports |
| Clients | Seule couche qui appelle des API externes (`SendAsync`, `GetAsync<T>`, `PostFormAsync`, `GetFromBodyAsync<T>`, …) |

Il n'y a pas de base de données : les tests sont conservés en mémoire jusqu'au redémarrage du processus. Téléchargez un rapport pour garder les résultats.

Voir [backend/README.md](backend/README.md) pour la configuration et le fonctionnement du moteur, [frontend/DESIGN_SYSTEM.md](frontend/DESIGN_SYSTEM.md) pour les jetons de design et les animations de l'interface, [DESIGN.md](DESIGN.md) pour les compromis de conception et les choix techniques, et [PLAN.md](PLAN.md) pour la feuille de route (documents en anglais).

## Feuille de route
- [x] API backend avec Swagger
- [x] Téléchargement des rapports (HTML, JSON, CSV)
- [x] Images Docker et Docker Compose
- [x] Interface React avec graphiques en direct
- [ ] Déploiement de l'interface sur GitHub Pages
- [ ] Valeurs dynamiques et alimentation par fichier CSV
- [ ] Assertions sur les réponses et seuils de réussite/échec

> **Utilisez cet outil de façon responsable :** ne testez que des systèmes qui vous appartiennent ou que vous êtes autorisé à tester.
