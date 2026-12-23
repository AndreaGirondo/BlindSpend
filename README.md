# BlindSpend

[![CI](https://github.com/AndreaGirondo/BrindSpend/actions/workflows/ci.yml/badge.svg)](https://github.com/AndreaGirondo/BrindSpend/actions/workflows/ci.yml)

**A privacy-first AI budgeting app: ask questions about your spending in plain language, and get answers from your real bank data — without the AI ever seeing that data.**

> "How much did I spend on restaurants this month?" · "Can I afford a weekend in Prague?"

> 🚧 Work in progress — see [Status](#status).

## How it works

The language model only understands the question and picks which function to call. The .NET API runs the calculation on its own database, and only an aggregated, rounded result goes back to the model.

| Level | What the AI can see |
|---|---|
| **Always** | The user's question, the category list, the functions it is allowed to call |
| **Filtered** | Aggregated, rounded totals (e.g. "≈ €310 on restaurants") — every send recorded in a transparency log |
| **Never** | Individual transactions, exact amounts, IBANs, names, raw bank labels, real balance |

- The model never writes SQL: it can only call **typed C# functions** such as `GetSpending(category, period)`.
- Everything sent to the model goes through a single `PrivacyFilter`, and every send is logged so the user can see exactly what the AI received.
- IBANs are masked (`FR76 •••• 1234`) as soon as they leave the bank provider.
- A total over fewer than 3 transactions would reveal them: the AI then only gets an upper bound ("less than 50 EUR").
- Categorisation by the AI (last resort) uses the merchant name of card payments only, never transfers or direct debits, where the "merchant" can be a person.

## Architecture

Clean Architecture, four projects — dependencies only point inward:

```
src/BlindSpend.Domain          entities and business rules — depends on nothing
src/BlindSpend.Application     use cases and interfaces (IBankDataProvider, ...)
src/BlindSpend.Infrastructure  EF Core, bank providers, AI clients
src/BlindSpend.Api             ASP.NET Core controllers, dependency injection
src/BlindSpend.AppHost         Aspire: runs PostgreSQL + API locally, dashboard with logs and traces
src/BlindSpend.ServiceDefaults Aspire: OpenTelemetry, health checks, resilience
src/BlindSpend.Web            React + TypeScript (Vite), API types generated from OpenAPI
tests/BlindSpend.UnitTests     xUnit tests
tests/BlindSpend.IntegrationTests  xUnit + Testcontainers on a real PostgreSQL
```

C4 diagrams, data model and sequence diagrams: [`docs/architecture`](docs/architecture/README.md).

## Tech stack

- **Back end:** C# / .NET 10, ASP.NET Core Web API, Entity Framework Core, PostgreSQL
- **AI:** Microsoft.Extensions.AI (`IChatClient`) — Ollama locally, an Azure-hosted model in production; ML.NET for local categorisation
- **Bank data:** Tink sandbox (PSD2), behind `IBankDataProvider`, plus a fake provider for demos
- **Front end:** React + TypeScript (Vite), typed API client generated from the OpenAPI document (`openapi-typescript`, `openapi-fetch`), Vitest + Testing Library
- **Tests & CI:** xUnit, GitHub Actions (format check, build with warnings as errors, tests)
- **Orchestration & observability:** Aspire (local PostgreSQL, OpenTelemetry dashboard)
- **Cloud:** local-first and Azure-ready — Azure Container Apps *(planned)*

## Getting started

Requires the .NET SDK version pinned in [`global.json`](global.json) and Docker.

```powershell
dotnet build
dotnet test        # integration tests start a throwaway PostgreSQL container: Docker must be running
cd src/BlindSpend.Web && npm ci && npm test   # front-end tests
```

To run the whole app locally (Docker must be running):

```powershell
dotnet run --project src/BlindSpend.AppHost
```

Aspire starts PostgreSQL (with pgAdmin), Ollama with the `llama3.2` model (first run: about 9 GB for the Ollama image and 2 GB for the model), the API and the React app, injects the connection strings, applies the migrations in Development, and prints the URL of its dashboard (logs, traces, metrics, health). Without a model, the app still runs: AI categorisation is skipped and the assistant answers 503.

On the first visit, create an account: it stays in your local database.

## Status

- [x] Domain model (transactions, accounts, categories, rules, AI exchange log) with unit tests
- [x] CI pipeline
- [x] Bank provider abstraction
- [x] Fake bank provider for demos (90 days of deterministic data)
- [x] Persistence: EF Core + PostgreSQL, migrations, integration tests on a real database (Testcontainers)
- [x] Aspire orchestration (PostgreSQL, OpenTelemetry, health checks)
- [x] Bank sync: deduplication, pending → booked, cancelled pending removed, saved atomically
- [x] Sync API endpoint: `POST /api/sync?days=90`
- [x] Categorisation chain, first three levels: aggregator → MCC → user rules (run after each sync)
- [x] User corrections: the category becomes final and a rule is learnt, so the same merchant is recognised next time
- [x] Categorisation level 4: local ML.NET classifier, trained on the user's own trusted categories, used only above 70 % confidence
- [x] Categorisation level 5: AI model (last resort, merchant name only)
- [x] Privacy filter, transparency log and AI assistant (`POST /api/questions`, `GET /api/transparency-log`), with tests for every privacy rule
- [ ] Tink sandbox provider
- [x] React front end: spending dashboard, transactions with one-click corrections, AI assistant showing what the AI received, transparency log
- [x] Sign-in: ASP.NET Core Identity with an `HttpOnly`, `SameSite=Strict` session cookie, CSRF header, lockout; every endpoint is protected by default and a test fails if one is left open
- [x] Per-user data: each user only sees their own accounts, transactions, rules and AI log (EF Core global query filters), tested with two users on the same bank
- [ ] Azure deployment
