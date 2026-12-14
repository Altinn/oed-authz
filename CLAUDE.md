# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

**oed-authz** is an ASP.NET Core 10 Web API that manages authorization for OED (Digital Estate / Digitalt Dødsbo) in Norway. It serves as a Policy Information Point (PIP) for Altinn Authorization and manages role assignments and proxy delegations among heirs in estate cases.

## Build and Test Commands

```bash
# Restore dependencies
dotnet restore

# Build
dotnet build

# Run all tests
dotnet test

# Run specific test
dotnet test --filter "FullyQualifiedName~ClassName.MethodName"

# Run with coverage
dotnet test --collect:"XPlat Code Coverage"

# Run application locally (https://localhost:7035, Swagger UI on /swagger).
# Needs PostgreSQL on localhost:5432: `docker-compose up -d` in the oed repository.
dotnet run --project src/oed-authz/oed-authz.csproj

# Add EF Core migration
dotnet ef migrations add MigrationName --project src/oed-authz

# Update database
dotnet ef database update --project src/oed-authz
```

CI runs on ubuntu-latest with .NET 11.x. The CD pipeline deploys to Azure App Service on merge to master.

## Architecture

### Solution Structure

```
src/oed-authz/       Main ASP.NET Core 10 Web API
test/oed-authz.UnitTests/        xUnit + FakeItEasy + FluentAssertions
test/oed-authz.IntegrationTests/ xUnit + Testcontainers.PostgreSQL (requires Docker)
```

### API Surface

| Endpoint | Auth Policy | Purpose |
|----------|-------------|---------|
| `POST /api/v1/authorization/roles/search` | External (`altinn:dd:authlookup`) | Estate role lookup for external consumers |
| `POST /api/v1/authorization/proxies/search` | External | Proxy assignment lookup |
| `POST /api/v1/authorization/proxies/add` | Internal (`altinn:dd:internal`) | Add proxy role |
| `POST /api/v1/authorization/proxies/remove` | Internal | Remove proxy role |
| `POST /api/v1/pip` | Internal | Policy Information Point for Altinn |
| `POST /api/v1/eventhandler` | Query param secret | CloudEvent receiver from Altinn |
| `GET /health`, `/health/details`, `/health/auth` | — | Health probes |

### Key Services and Patterns

**AltinnEventHandlerService** — processes CloudEvents from Altinn, updates court-assigned role assignments. Uses `EventCursor` to detect and discard out-of-order events per estate/event-type pair.

**PipService** — resolves roles for Altinn Authorization PIP lookups; filters based on caller scope.

**ProxyManagementService** — manages individual proxy assignments and auto-assigns/revokes collective proxy roles when all heirs delegate to the same recipient.

**RoleAssignmentsRepository / EventCursorRepository** — EF Core data access. The app uses two DB users: `oedpgadmin` for migrations (startup) and `oedpguser` for runtime queries.

### Role Types

- **Court-assigned**: `urn:domstolene:digitaltdodsbo:formuesfullmakt`, `urn:domstolene:digitaltdodsbo:skifteattest`
- **Individual proxy**: `urn:altinn:digitaltdodsbo:skiftefullmakt:individuell`
- **Collective proxy**: `urn:altinn:digitaltdodsbo:skiftefullmakt:kollektiv` (auto-managed)
- **Superadmin role**: filtered from all external-facing responses

### Authentication

Two JWT handlers registered under a policy scheme that routes by the token's issuer host. **The scheme names do not say what they validate in deployed environments**: dd-infrastructure (`web-app-authz.tf`) sets the two well-known endpoints the other way round from the local `appsettings.json` defaults, in TT02 and production alike.

| Scheme / setting | Deployed (prod / TT02) | Local default |
|---|---|---|
| `Maskinporten` / `MaskinportenOauth2WellKnownEndpoint` | Altinn platform: `platform.altinn.no` / `platform.tt02.altinn.no` | `test.maskinporten.no` |
| `MaskinportenAuxillary` / `MaskinportenAuxillaryOauth2WellKnownEndpoint` | Maskinporten: `maskinporten.no` / `test.maskinporten.no` | `platform.tt02.altinn.no` |

So production Maskinporten tokens are validated by `MaskinportenAuxillary`; it is not a non-prod-only scheme. The routing compares only the issuer's **host** with each endpoint's host, so a token whose issuer has a matching host but another path still goes to that bearer scheme. The selected scheme then validates the full issuer and the signature against its own metadata, which is where such a token fails. Only a token whose issuer host matches neither endpoint (or that has no readable issuer) goes to `RejectedIssuerAuthenticationHandler`.

Event handler uses a query parameter secret (`OedEventAuthKey`) instead of JWT.

### Database

PostgreSQL 13+, schema `oedauthz`. Tables: `roleassignments`, `eventcursor`. Migrations run automatically on startup using the admin connection string.

Local development connection strings (from `appsettings.Development.json`):
- User: `Server=localhost;Username=oedpguser;Database=oedauthz;Port=5432;Password=secret;SSLMode=Prefer`
- Admin: `Server=localhost;Username=oedpgadmin;Database=oedauthz;Port=5432;Password=secret;SSLMode=Prefer`

### Configuration

`appsettings.json` holds non-secret settings (`GeneralSettings`). Secrets (connection strings, event auth key) are injected via Azure Key Vault in production. In development they come from `appsettings.Development.json`, so a local run needs no secrets and no Key Vault; `dotnet user-secrets` can override them.

```json
{
  "GeneralSettings": {
    "MaskinportenOauth2WellKnownEndpoint": "...",
    "MaskinportenAuxillaryOauth2WellKnownEndpoint": "...",
    "OedEventAuthQueryParameter": "auth"
  },
  "Secrets": {
    "PostgreSqlUserConnectionString": "",
    "PostgreSqlAdminConnectionString": "",
    "OedEventAuthKey": ""
  }
}
```

Optional: set `APPLICATIONINSIGHTS_CONNECTION_STRING` env var to enable telemetry. It goes through the Azure Monitor OpenTelemetry distro (`Infrastructure/Telemetry/ServiceCollectionExtensions.cs`) with sampling off: sampling drops no request, and no log line that passes the configured log levels. The log levels still filter: `Logging:OpenTelemetry` in `appsettings.json` keeps `Microsoft.AspNetCore` at `Warning`, so ASP.NET Core's per-request Information logs are never sent. A `Logging:ApplicationInsights` section no longer has any effect. Log scopes are included (`IncludeScopes`), so the `Consumer` that `ConsumerLoggingMiddleware` adds reaches each log line's custom dimensions. The middleware also tags the request itself with `Consumer` (`customDimensions.Consumer` in `requests`, `Unknown` without a consumer claim): in production most calls write no log line at Information, so use `requests` to see who calls the API.

## Claude Automations

Project-level `.claude/` directory configures automated behaviors:
- **PostToolUse hook**: `dotnet format` runs automatically after every `.cs` file edit — no need to format manually.
- **PreToolUse hook**: Editing `appsettings.Development.json` is blocked; make those changes manually.
- **Subagents**: `migration-reviewer` (safety-checks EF Core migrations), `security-reviewer` (auth/SSN/scope checks).
- **Skill**: `/create-migration` — scaffolds, reviews, and optionally applies a new EF Core migration.

## Code Style

- Uses C# 14 `extension` member syntax (not `static` class extension methods) — see `EstateCaseUpdatedEventExtensions.cs` for an example.
- Nullable reference types enabled; interfaces live flat in `src/oed-authz/Interfaces/`, services in `src/oed-authz/Services/`.

## Important Constraints

- Integration tests require Docker (Testcontainers spins up a real PostgreSQL container).
- Roles must not be cached by external consumers — they can change at any time.
- Only Norwegian 11-digit SSNs are supported as identifiers.
- Out-of-order CloudEvents are silently discarded based on the `EventCursor` timestamp tracking.

## Source control
- Write the commit subject as a plain imperative sentence, with no Conventional Commits type (`fix:`, `chore(deps):`). Start it with the oed issue the commit belongs to, written `Altinn/oed#<number>`, when it is obvious which issue that is: `Altinn/oed#1956 Store declaration PDFs in blob storage`. A commit made by squashing a branch carries the same tag.
- The issue is obvious when the branch name carries the number (`feature/1962-nuget-updates` gives `Altinn/oed#1962`), or when the user, the conversation or the PR names it. In every other case, ask which issue the commit belongs to, or whether there is one, before committing: a branch without a number (`master`), more than one candidate issue, or an issue guessed from the topic of the change.
