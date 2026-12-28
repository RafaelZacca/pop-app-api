# 🎧 PopApp API

PopApp API is the backend solution for the [PopApp Mobile](https://github.com/RafaelZacca/PopApp-Mobile) application. It handles user authentication, audio recognition, song metadata, and recommendations through external music APIs (AudD & LastFM), and persists data using Entity Framework Core and SQL Server.
This is a PoC, which means this has been developed under the purpose of trying and learning the technology, and there is no intention of putting this App on production.

---

## ✨ Features

- JWT-based authentication
- Audio recognition using [AudD](https://audd.io/)
- Song recommendations via [Last.fm](https://www.last.fm/api)
- Modular architecture: API / Core / Database
- Auto-generated Swagger documentation via Swashbuckle
- Entity Framework Core (Code First)

---

## 🧠 Tech Stack

- **.NET 5**
- **ASP.NET Core Web API**
- **Entity Framework Core** (SQL Server)
- **Swashbuckle.AspNetCore** for Swagger UI
- **Newtonsoft.Json** for advanced JSON handling

---

## 🗂️ Project Structure

```
pop-app-api/
├── .github/            # CI workflow and coverage comparison script
├── PopAppApi/          # API project (API.csproj): controllers, startup, appsettings*.json
├── Core/               # Business logic, AudD/Last.fm clients and models
├── Database/           # Entity models, EF Core context, migrations
├── Core.Tests/         # xUnit unit tests for Core and the API's request models and Swagger document
├── PopAppApi.sln       # Solution file
├── Dockerfile          # API image (.NET 5 SDK build, ASP.NET runtime)
├── docker-compose.yml  # API + SQL Server for local runs
├── .env.example        # Compose settings template
└── README.md
```

---

## ⚙️ Configuration

The API reads its settings from `appsettings.json`, `appsettings.<Environment>.json`, environment variables (`Section__Key`, e.g. `Security__JwtKey`) and command-line arguments, nothing else, so a file such as `appsettings.Local.json` is not loaded. `PopAppApi/appsettings.Example.json` (below) lists the application settings; `Database:MigrateOnStartup` (off by default) is covered in the Docker section. With Docker the values come from `.env`; for a bare run, set them as environment variables (see Getting Started, step 4).

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft": "Warning",
      "Microsoft.Hosting.Lifetime": "Information"
    }
  },
  "ConnectionStrings": {
    "DefaultConnection": "YOUR-DB-CONNECTION-STRING"
  },
  "Api": {
    "AudDUrl": "https://api.audd.io/",
    "LastFMUrl": "http://ws.audioscrobbler.com/2.0/"
  },
  "Idempotency": {
    "TtlSeconds": 120,
    "MaxEntries": 1000
  },
  "Security": {
    "AudDKey": "",
    "LastFMKey": "YOUR-LASTFM-KEY",
    "JwtKey": "YOUR-JWT-KEY"
  }
}
```

The API checks these settings at startup and stops with exit code 1 and one error entry naming every invalid key:
- `Security:JwtKey`: at least 32 bytes in UTF-8 (the `YOUR-JWT-KEY` placeholder is too short). Generate one with `openssl rand -base64 32`.
- `ConnectionStrings:DefaultConnection`: must be set.
- `Api:AudDUrl` and `Api:LastFMUrl`: absolute http or https URLs.
- `Idempotency:TtlSeconds` and `Idempotency:MaxEntries`: optional, positive whole numbers (defaults 120 and 1000).

---

## 🐳 Run with Docker

Runs the API and a SQL Server with one command. No .NET SDK or SQL Server install is needed.

### Prerequisites
- [Docker Desktop](https://www.docker.com/products/docker-desktop/), or [Colima](https://github.com/abiosoft/colima) with the Docker CLI and Compose v2.
- On Apple Silicon, turn on Rosetta (SQL Server images are amd64 only):
  - Docker Desktop: *Settings → General → Use Rosetta for x86_64/amd64 emulation on Apple Silicon*.
  - Colima: `colima start --vm-type vz --vz-rosetta --memory 4`
- About 2 GB of memory for SQL Server.

### 1. Set up the environment
```bash
cp .env.example .env
```
The example values are **local development only** and work unedited. For anything shared, replace `MSSQL_SA_PASSWORD` and `JWT_KEY` (for example with `openssl rand -base64 32`; the SA password must meet SQL Server's complexity policy).

### 2. Start
```bash
docker compose up -d --build
```
This starts SQL Server, waits until it is healthy, then starts the API, which applies the EF Core migrations on startup (`Database__MigrateOnStartup=true`).

| What | URL |
|---|---|
| Swagger UI | `http://localhost:5080/` |
| Login (creates the user on first call) | `POST http://localhost:5080/auth` with body `{ "userName": "...", "password": "..." }` |
| Health | `http://localhost:5080/health` |

Status and logs:
```bash
docker compose ps
docker compose logs -f api
```

### 3. Stop and reset
```bash
docker compose down        # stop; data is kept in the mssql-data volume
docker compose down -v     # reset: also delete the database volume
docker compose up -d       # start again (schema is re-applied on a fresh volume)
```

### Notes
- SQL Server listens on `127.0.0.1:${MSSQL_PORT}` (default `1433`) only, for local tools.
- Change `API_PORT` / `MSSQL_PORT` in `.env` if those ports are taken. Port 5000 is avoided because the macOS AirPlay Receiver listens on it.
- The API is published on all interfaces (so a phone on the same network can reach it) and runs with `ASPNETCORE_ENVIRONMENT=Production`, so errors return no developer exception page. It runs as a non-root user and listens on port 8080 inside the container.
- Changing `MSSQL_SA_PASSWORD` after the first start needs `docker compose down -v`, because SQL Server keeps the password in the volume.
- Real audio recognition needs only AudD and Last.fm keys (`AUDD_KEY`, `LASTFM_KEY`). The API uploads the recording to AudD with the recognition request and doesn't store it, so recognition works on a local run without a public URL.
- To test recognition locally without keys, set `AUDD_URL` and `LASTFM_URL` in `.env` to a stub HTTP server on the host, e.g. `http://host.docker.internal:<port>/audd/` and `http://host.docker.internal:<port>/lastfm/`. The AudD stub receives a `multipart/form-data` POST with the audio in a `file` part (plus `return` and, when `AUDD_KEY` is set, `api_token`). Leave both blank to use the real services.
- The API checks its settings at startup and stops with exit code 1 and one error entry naming every invalid key, shown in `docker compose logs api`. The checked settings are `JWT_KEY` (at least 32 bytes in UTF-8), `AUDD_URL` / `LASTFM_URL` (an absolute http or https URL), `IDEMPOTENCY_TTL_SECONDS` / `IDEMPOTENCY_MAX_ENTRIES` (positive whole numbers, when set), and on a bare `dotnet run` also `ConnectionStrings:DefaultConnection` (Compose always sets it). With the `restart: unless-stopped` policy, Compose keeps restarting the container (`docker ps` shows `Restarting (1)`, with one `fail:` entry per start). After fixing `.env`, run `docker compose up -d`: it recreates the container with the new values, while `docker compose restart` keeps the old ones.
- `POST /recognitions` responses: `200` with the song (`name`, `artistName`) and `recommendedSongs`, each with `name`, `artistName` and `image` (an empty `recommendedSongs` if Last.fm fails), `400` invalid or missing `base64`, `404` no song recognized, `422` audio AudD can't process, `502` recognition service error or unreachable, `504` recognition service timeout. Errors are plain text. Recordings are sent to AudD and never stored or served by the API.
- `POST /recognitions` accepts an optional `Idempotency-Key` header (1 to 64 characters from `A-Za-z0-9._-`), e.g. a UUID per recording. When the same user repeats the same key and recording within `IDEMPOTENCY_TTL_SECONDS` (120 by default), the API returns the first `200` again with `Idempotency-Replayed: true` and doesn't call AudD or Last.fm again. A repeat that arrives while the first request is still running waits for it and gets the same response. Failures are not kept, so a retry with the same key recognizes again. A used key with a different recording gets `422`, and an invalid key (or more than one) gets `400`, both plain text. Keys are kept in memory (at most `IDEMPOTENCY_MAX_ENTRIES`, oldest dropped first): they are lost on restart and aren't shared between instances.
- The .NET 5 (end-of-life) and SQL Server images are used as-is for this PoC.

---

## 🚀 Getting Started

### 1. Clone the repository
```bash
git clone https://github.com/RafaelZacca/PopApp-API.git
cd PopApp-API
```

### 2. Open in Visual Studio (or VS Code)

### 3. Set `API` as startup project

### 4. Set the settings and apply migrations (if needed)
Export the settings first, in the shell you use for this step and the next one: `dotnet ef` needs the connection string, and the API checks all four at startup. If you run from the IDE, set the same variables in its run configuration.
```bash
export Security__JwtKey="$(openssl rand -base64 32)"   # at least 32 bytes in UTF-8
export ConnectionStrings__DefaultConnection="Server=localhost,1433;Database=PopApp;User Id=sa;Password=<password>;"
export Api__AudDUrl="https://api.audd.io/"
export Api__LastFMUrl="http://ws.audioscrobbler.com/2.0/"
```
Real audio recognition also needs `Security__AudDKey` and `Security__LastFMKey`.

```bash
dotnet ef database update --project Database --startup-project PopAppApi
```

### 5. Run the project
```bash
dotnet run --project PopAppApi
```

The API checks four settings at startup: `Security:JwtKey` (at least 32 bytes), `ConnectionStrings:DefaultConnection`, `Api:AudDUrl` and `Api:LastFMUrl` (absolute http or https URLs). If any of them is missing or invalid, it exits with code 1 and an error naming every invalid setting, so export all four from step 4 first.

`dotnet run` uses the `API` launch profile (`PopAppApi/Properties/launchSettings.json`): the `Development` environment, `https://localhost:5001` and `http://localhost:5000` (which redirects to https). HTTPS needs the .NET development certificate; without it, startup fails with "Unable to configure HTTPS endpoint". Create and trust it once:
```bash
dotnet dev-certs https --trust
```

If port 5000 is taken (the macOS AirPlay Receiver listens on it), or to use plain http without the certificate, pick the URL yourself:
```bash
dotnet run --project PopAppApi -- --urls http://localhost:5090
```

Swagger UI is at the root of whichever URL the API listens on, e.g. `https://localhost:5001/`.

---

## 🧪 Tests

Unit tests (xUnit) cover the AudD upload and error handling, the Last.fm error handling, the input checks of `POST /recognitions`, the startup checks of the JWT key, the connection string, the upstream URLs and the idempotency limits, the idempotency store and the `Idempotency-Key` handling, the `POST /auth` request model, and the generated Swagger document (paths, request schemas and the recognition response):
```bash
dotnet test PopAppApi.sln
```
Without a local .NET 5 SDK, run them in the SDK image:
```bash
docker run --rm -v "$PWD":/src -w /src mcr.microsoft.com/dotnet/sdk:5.0 dotnet test PopAppApi.sln
```

---

## ✅ Continuous Integration

Every pull request into `development` and every push to `development` runs the [CI workflow](.github/workflows/ci.yml) in the same `mcr.microsoft.com/dotnet/sdk:5.0` image: `dotnet restore`, `dotnet build`, and the unit tests with line and branch coverage collected by coverlet (`dotnet test --collect "XPlat Code Coverage"`).

On a pull request, the workflow also checks out the base branch and measures its coverage in the same run, with the same command and the pull request's `Core.Tests/Core.Tests.csproj`. It fails if line or branch coverage drops by more than 0.1 percentage points ([`.github/scripts/coverage-compare.js`](.github/scripts/coverage-compare.js)). On `development` it only prints the numbers. Coverage counts every class in the `API`, `Core` and `Database` assemblies, so new code that no test runs lowers it.

---

## 🔒 Authentication

The API uses JWT tokens. `POST /auth` takes `{ "userName": "...", "password": "..." }`, both required, and returns `200` with `{ "token": "..." }` (the user is created on the first call). It returns `400` ProblemDetails, with `errors` naming the field when one is missing or blank, and without `errors` for a wrong password. Use the returned token in the `Authorization` header of your requests:

```
Authorization: Bearer <your-token>
```

---

## 📦 Dependencies

### API Project
- `Microsoft.AspNetCore.Authentication.JwtBearer`
- `Microsoft.AspNetCore.Mvc.Abstractions`
- `Swashbuckle.AspNetCore`

### Core Project
- `Microsoft.Extensions.Configuration.Abstractions`
- `Microsoft.Extensions.Identity.Core`
- `Newtonsoft.Json`

### Database Project
- `Microsoft.EntityFrameworkCore`
- `Microsoft.EntityFrameworkCore.SqlServer`
- `Microsoft.EntityFrameworkCore.Design`
- `Microsoft.EntityFrameworkCore.Tools`

### Test Project
- `Microsoft.NET.Test.Sdk`
- `xunit`
- `xunit.runner.visualstudio`
- `coverlet.collector`

---

## 🔗 Frontend Integration

This backend is consumed by the [PopApp Mobile](https://github.com/RafaelZacca/PopApp-Mobile) frontend via REST API.

The API doesn't configure CORS. The React Native app isn't subject to it; a browser front end served from another origin would need a CORS policy added.

---

## 🧭 API Documentation

Swagger UI is available at the root: `http://localhost:5080/` with Docker (or your `API_PORT`), `https://localhost:5001/` with `dotnet run`.

The OpenAPI document is at `/swagger/v1/swagger.json`.
