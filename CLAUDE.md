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

<!-- coderabbit-ai-generated:v1 -->

<!-- coderabbit-ai-generated-section:v1:90cbf60e6abd19d0833a6a51c9d144856d3f63f532f18a0b59ad9f6a79860a83 -->

So production Maskinporten tokens are validated by `MaskinportenAuxillary`; it is not a non-prod-only scheme. The selector routes a token to the bearer scheme whose configured endpoint host matches the issuer host, regardless of the issuer path. If the issuer host matches neither endpoint, the selector routes the token to `RejectedIssuerAuthenticationHandler`. The selected bearer scheme still validates the full issuer and signature against its own metadata.

<!-- /coderabbit-ai-generated:v1 -->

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

<!-- coderabbit-ai-generated:v1 -->

<!-- coderabbit-ai-generated-section:v1:470d91f42731b58a672697ba6ceef5c02c74d33d0816643473241e85be405914 -->

Optional: set `APPLICATIONINSIGHTS_CONNECTION_STRING` env var to enable telemetry. It goes through the Azure Monitor OpenTelemetry distro (`Infrastructure/Telemetry/ServiceCollectionExtensions.cs`) with sampling disabled. Sampling does not discard logs that pass the configured levels. The `Logging:OpenTelemetry` settings in `appsettings.json` set `Microsoft.AspNetCore` to `Warning`, so its `Information` logs are filtered out. A `Logging:ApplicationInsights` section no longer has any effect.

<!-- /coderabbit-ai-generated:v1 -->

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
