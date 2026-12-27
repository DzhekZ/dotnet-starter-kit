# FSH.Starter

Your application, generated from the **FSH .NET Starter Kit** — a production-ready modular
.NET 10 monolith with two React 19 apps, multitenancy, identity, background jobs, and
cloud-native deploy.

You **own all of this source**. There are no framework NuGet packages to track or upgrade —
the shared code lives in `src/BuildingBlocks` and is yours to change.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
<!--#if (frontend) -->
- [Node.js 20.19+ or 22.13+](https://nodejs.org) — for the React apps
<!--#endif -->
<!--#if (aspire) -->
- [Docker](https://www.docker.com/) — Postgres, Redis, RustFS (orchestrated by Aspire)
<!--#else -->
- [Docker](https://www.docker.com/) — Postgres, Redis, RustFS (via Docker Compose)
<!--#endif -->

## Quick start

<!--#if (aspire) -->
### Everything at once (recommended) — .NET Aspire

```bash
dotnet run --project src/Host/FSH.Starter.AppHost
```

<!--#if (frontend) -->
Aspire starts Postgres, Redis, and RustFS, runs database migrations, then launches the API
**and both React apps**.
<!--#else -->
Aspire starts Postgres, Redis, and RustFS, runs database migrations, then launches the API.
<!--#endif -->

| Surface | URL |
|---|---|
| Aspire dashboard | https://localhost:15888 |
| API + Scalar docs | https://localhost:7030/scalar |
<!--#if (frontend) -->
| Admin console | http://localhost:5173 |
| Tenant dashboard | http://localhost:5174 |
<!--#endif -->

<!--#endif -->
### Backend only

The API's default connection string expects Postgres on `localhost:5432` (user `postgres`,
password `password`). Redis is optional in development: leave `CachingOptions:Redis` empty
and caching stays in memory.

```bash
docker run -d --name fsh-postgres -e POSTGRES_PASSWORD=password -p 5432:5432 postgres:18-alpine
dotnet run --project src/Host/FSH.Starter.DbMigrator -- apply --seed
dotnet run --project src/Host/FSH.Starter.Api      # → https://localhost:7030/scalar
```

<!--#if (frontend) -->
### Frontend only (against a running API)

```bash
cd clients/admin     && npm install && npm run dev   # → http://localhost:5173
cd clients/dashboard && npm install && npm run dev   # → http://localhost:5174
```

The React apps read their API URL at runtime from `public/config.json` — no rebuild to repoint.

<!--#endif -->
## Project structure

```
src/
  BuildingBlocks/      Shared framework libraries — yours to modify
  Modules/             Bounded contexts: Identity, Multitenancy, Auditing, Billing,
                       Catalog, Chat, Files, Notifications, Tickets, Webhooks
  Host/
    FSH.Starter.Api/                    API composition root
<!--#if (aspire) -->
    FSH.Starter.AppHost/                .NET Aspire orchestrator
<!--#endif -->
    FSH.Starter.DbMigrator/             One-shot migrate / seed runner
    FSH.Starter.Migrations.PostgreSQL/  EF Core migrations
  Tests/               Unit, integration (Testcontainers), and architecture tests
<!--#if (frontend) -->
clients/
  admin/               Operator console (React 19 + Vite + Tailwind)
  dashboard/           Tenant app (React 19 + Vite + Tailwind, SSE live feed)
<!--#endif -->
deploy/
  docker/              Production docker-compose + .env
  terraform/           AWS infrastructure (ECS, RDS, ElastiCache, S3)
```

## Database

<!--#if (aspire) -->
Migrations run automatically under Aspire. To apply them yourself:
<!--#else -->
Apply migrations and seed the root tenant before the first API run:
<!--#endif -->

```bash
dotnet run --project src/Host/FSH.Starter.DbMigrator -- apply --seed
```

## Make it yours — first-run checklist

This project shipped with sensible defaults. Before production:

- [ ] **Secrets** — set strong values in `deploy/docker/.env` (the `fsh` CLI generates these
      for you; otherwise `cp deploy/docker/.env.example deploy/docker/.env` and fill them in).
      Never commit `.env`.
<!--#if (frontend) -->
- [ ] **Logo** — replace `clients/admin/public/logo-fullstackhero.png` and
      `clients/dashboard/public/logo-fullstackhero.png` with your own.
<!--#endif -->
- [ ] **Mail** — configure SMTP / SendGrid under `MailOptions` in
      `src/Host/FSH.Starter.Api/appsettings.json`.
- [ ] **OpenAPI contact** — update `OpenApiOptions.Contact` in `appsettings.json`.
- [ ] **Container registry & infra** — set your registry and review bucket / database names
      in `deploy/terraform/apps/starter/**/variables.tf` and `terraform.tfvars`.

## Security checks before public deployment

Run the API with the effective environment set to `Production`. Startup requires
`CorsOptions:AllowAll=false`, security headers and rate limiting enabled, and
`OpenApiOptions:Enabled=false`. Set `FrontendOptions:DefaultOrigin` and the entries in
both origin lists to canonical HTTPS origins such as `https://app.example.com`
(no trailing slash, explicit default port, credentials or path). Configure at least
one CORS origin. Only list domains you control. Keep the frontend link and CORS
lists separate. Restart after changing settings.

The generated project excludes the upstream GitHub workflows. Add these checks to
your CI on pull requests and on a weekly schedule, with access to advisory feeds.
Block releases on command failures. Integration tests need Docker.

```sh
dotnet restore src/FSH.Starter.slnx -p:NuGetAudit=true -p:NuGetAuditMode=all -p:NuGetAuditLevel=low -warnaserror
dotnet test src/FSH.Starter.slnx --no-restore -c Release
<!--#if (frontend) -->
npm --prefix clients/admin audit --audit-level=high
npm --prefix clients/dashboard audit --audit-level=high
<!--#endif -->
```

Use the [OWASP Top 10:2025](https://owasp.org/Top10/2025/) as a review checklist.
The checks below provide partial coverage. Repeat the deployment checks for each new app.

| Risk | Existing checks or controls | Before release |
| --- | --- | --- |
| A01 Access control | PermissionEnforcementTests and tenant isolation tests | Test each new resource across roles and tenants |
| A02 Misconfiguration | ProductionSecurityTests and SecurityHeadersTests | Restrict hosts and trusted proxies, keep management endpoints private, verify SPA headers |
| A03 Supply chain | NuGet and npm commands above | Scan container images and review dependency changes |
| A04 Cryptography | JWT options validation and webhook secret protection tests | Enforce TLS, provision unique random secrets and test rotation |
| A05 Injection | HandlerValidatorPairingTests checks validator presence only | Review SQL parameterization and HTML rendering, enable C# and JS/TS static analysis |
| A06 Design | RateLimitingTests and upload validation tests | Model abuse of registration, uploads and costly operations |
| A07 Authentication | AccountLockoutTests, TwoFactorAuthTests and refresh token tests | Rotate bootstrap credentials and require MFA for operators |
| A08 Integrity | WebhookSignatureTests | Verify artifact provenance and restrict release permissions |
| A09 Logging and alerting | AuditTenantIsolationTests | Check redaction and trigger a test alert for repeated failed logins |
| A10 Exceptional conditions | GlobalExceptionHandlerTests | Verify safe errors during database and cache outages |

## Production (Docker Compose)

```bash
cd deploy/docker
# .env is generated for you by the fsh CLI; otherwise: cp .env.example .env && edit
docker compose up -d --build
```

Sign in to the admin console as `admin@root.com` using the `SEED_ADMIN_PASSWORD` from your
`.env`, then rotate it from Settings → Security.

## Adding a feature

1. Contracts command/query in `src/Modules/{Module}.Contracts/v1/{Area}/{Feature}/`
2. Handler + FluentValidation validator in `src/Modules/{Module}/Features/...`
3. Endpoint, wired into the module's `MapEndpoints()`
4. Tests

## Running tests

```bash
dotnet test src/FSH.Starter.slnx       # integration tests require Docker
```

## Learn more

- [FSH Documentation](https://fullstackhero.net)
- [Source & issues](https://github.com/fullstackhero/dotnet-starter-kit)
