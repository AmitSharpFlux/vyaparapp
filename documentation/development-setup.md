# Development Setup

## Prerequisites

- .NET SDK 10.0.401 or a compatible 10.0 patch SDK.
- Node.js 22.12 or later in the Node 22 LTS line.
- npm 10 or later.
- PostgreSQL 18 (PostgreSQL 16+ is acceptable for local development).
- Redis 8 (Redis 7+ is acceptable for local development).
- Docker Desktop is optional.

## Option A: Start Dependencies with Docker

From the repository root:

```powershell
docker compose up -d
docker compose ps
```

Defaults:

- PostgreSQL: `localhost:5432`, database `vyapar`, user `vyapar`.
- Redis: `localhost:6379`.

The committed credentials are local examples only. Copy `.env.example` to `.env` and replace the local password when needed. Never use these defaults in a shared or production environment.

## Option B: Use Local PostgreSQL and Redis

Create a PostgreSQL database/user and set environment variables in the shell that starts the API or worker:

```powershell
$env:ConnectionStrings__VyaparDatabase='Host=localhost;Port=5432;Database=vyapar;Username=vyapar;Password=your_local_password'
$env:Redis__Configuration='localhost:6379,abortConnect=false,connectTimeout=1500,syncTimeout=1500'
$env:Redis__InstanceName='vyapar:development:'
```

ASP.NET Core environment variables use `__` for nested configuration. Environment values override `appsettings.json` and `appsettings.Development.json`.

## Restore and Build Backend

```powershell
cd backend
dotnet restore Vyapar.sln
dotnet build Vyapar.sln -m:1 /p:UseSharedCompilation=false
```

`-m:1` is useful in restricted environments; a normal developer machine may use `dotnet build Vyapar.sln`.

## Run API

```powershell
cd backend
dotnet run --project src/Vyapar.Api
```

- API: `http://localhost:5246`
- Swagger: `http://localhost:5246/swagger`
- Aggregated dependency health: `http://localhost:5246/api/v1/health`
- Liveness: `http://localhost:5246/health/live`
- Readiness: `http://localhost:5246/health/ready`

The API starts if Redis is unavailable. Redis appears as `Degraded`. PostgreSQL is authoritative, so readiness is `Unhealthy` when PostgreSQL cannot connect.

## Run Worker

```powershell
cd backend
$env:DOTNET_ENVIRONMENT='Development'
dotnet run --project src/Vyapar.Worker
```

The worker logs PostgreSQL and Redis status every 30 seconds and responds to graceful shutdown (`Ctrl+C`).

## Run Frontend

```powershell
cd frontend
npm install
npm start
```

Open `http://localhost:4200`. Development configuration calls `http://localhost:5246/api/v1`. Production uses the relative `/api/v1` URL for reverse-proxy deployment.

## Build and Test Frontend

```powershell
cd frontend
npm run build
npm test -- --watch=false
```

The production build emits the Angular service worker and web manifest. Service workers are disabled during normal `ng serve` development.

## Configuration Safety

- Do not put real passwords, tokens, or production connection strings in appsettings files.
- Use environment variables, .NET user secrets for local work, or a managed secret store in deployed environments.
- `.env`, `appsettings.Local.json`, and `secrets.json` are ignored.
