# BlindSpend — guide for Claude Code

## Règles du développeur (à respecter en priorité)

Règles ajoutées au fur et à mesure. Elles priment sur tout le reste de ce fichier.

- **Commits : aucune mention de Claude.** Jamais de ligne `Co-Authored-By: Claude ...` ni de « Generated with Claude Code » dans les messages de commit ou les descriptions de PR. Le seul auteur visible est le développeur.
- **Pas de vibe coding.** Le développeur écrit le projet lui-même ; Claude guide. À chaque étape : expliquer ce qu'on va faire et pourquoi, puis attendre son accord. Ne jamais enchaîner plusieurs actions (code, commit, push, refacto) de sa propre initiative. Écrire du code seulement quand il le demande explicitement.
- **Commentaires légers en `//`, pas de commentaires XML** (`/// <summary>`, `<remarks>`…). Une ligne courte là où elle apporte quelque chose (règle métier, donnée sensible, choix non évident) ; les explications détaillées se donnent dans la conversation.
- **Git : Claude ne commite ni ne pousse lui-même.** Dès qu'une étape est terminée et vérifiée (build, tests, format), il propose les commandes `git add` / `git commit` / `git push` prêtes à copier ; le développeur les lance.
- **Réponses courtes.** Aller à l'essentiel, pas de longues explications sauf si le développeur les demande.
- **Claude gère l'écriture des tests unitaires.** Le développeur écrit le code métier ; Claude écrit les tests correspondants.
- **Toujours penser aux tests unitaires.** À chaque étape qui ajoute ou modifie de la logique (validation, règle métier, règle de confidentialité), proposer les tests utiles correspondants avant de passer à la suite.

## What this project is

BlindSpend is a privacy-first AI budgeting app. Users ask questions about their spending in natural language ("How much did I spend on restaurants this month?", "Can I afford a weekend in Prague?") and get answers based on their real data, **without the AI ever seeing that data**.

It is a public portfolio project: the goal is clean, well-tested, idiomatic C# / .NET that a recruiter (banking / enterprise .NET) can read. Prefer clarity and good practice over cleverness.

## Stack

- **Back end:** C# / ASP.NET Core Web API (.NET 10, SDK pinned in `global.json`), controllers (not minimal APIs), Entity Framework Core, PostgreSQL
- **AI:** Microsoft.Extensions.AI (`IChatClient`) with a local model via Ollama; ML.NET for local classification
- **Bank data:** Tink sandbox in V1, behind `IBankDataProvider` (plus a `FakeDataProvider` for demos)
- **Front end:** `src/BlindSpend.Web` — React 19 + TypeScript (Vite), `openapi-fetch` client typed by `openapi-typescript` from the OpenAPI document written at API build time; Vitest + Testing Library; oxlint
- **Tests:** xUnit + Moq, aiming for high coverage
- **CI/CD:** GitHub Actions (`.github/workflows/ci.yml`: format, build, test on every push/PR to `main`)
- **Orchestration:** Aspire runs PostgreSQL + pgAdmin, Ollama, the API and the React app; OpenTelemetry in the Aspire dashboard

## Azure strategy (decided)

Local-first now, Azure-ready by design; Azure deployment comes last. The target cloud is Azure (it also serves as preparation for the Microsoft AI-200 exam).

- **AI:** Ollama locally and in tests; an Azure-hosted model in production, both behind `IChatClient` — switched by configuration, never by code.
- **Every external service sits behind an Application interface** (`IChatClient`, `IBankDataProvider`, later `IMessagePublisher`, `ICache`, ...). Moving to Azure = a new Infrastructure implementation, nothing else changes.
- **Nothing hard-coded:** URLs, model names, connection strings go through configuration (Options pattern). Secrets in user-secrets locally, Azure Key Vault later.
- **Aspire as soon as PostgreSQL arrives:** runs everything locally (PostgreSQL, Redis, Ollama, Cosmos DB and Service Bus emulators) and provides OpenTelemetry; deployed later with `azd` to Azure Container Apps.
- **No speculative abstractions:** an interface is created only when a feature needs it.
- **Cost:** no Azure spending during development. When deploying: free tiers first, a budget alert, one resource group, `azd down` after use.

Azure services planned later (mapped to AI-200): Container Registry + Container Apps, Azure Database for PostgreSQL (+ pgvector), Cosmos DB (`AiExchangeLog`, change feed), Managed Redis (cache), Service Bus + Event Grid + Functions (background sync), Key Vault, App Configuration, Application Insights (OpenTelemetry, KQL).

Dev environment: Windows 11, PowerShell, Visual Studio 2026. Repo at `C:\dev\BlindSpend`.

## Solution structure (Clean Architecture)

```
src/BlindSpend.Domain          entities, enums, value objects — depends on nothing
src/BlindSpend.Application     use cases, services, interfaces (IBankDataProvider, ...) — depends on Domain
src/BlindSpend.Infrastructure  EF Core, Tink, Ollama, ML.NET implementations — depends on Application
src/BlindSpend.Api             controllers, DI composition, configuration — depends on Infrastructure
src/BlindSpend.AppHost         Aspire orchestration (PostgreSQL + pgAdmin, Ollama, API, React app, dashboard) — dev only
src/BlindSpend.ServiceDefaults Aspire shared defaults: OpenTelemetry, health checks, resilience — referenced by Api
src/BlindSpend.Web            React app; openapi/BlindSpend.Api.json is regenerated by every API build, src/api/schema.ts by "npm run generate:api" (CI checks both are committed up to date)
tests/BlindSpend.UnitTests     xUnit tests — references Application and Infrastructure
tests/BlindSpend.IntegrationTests  xUnit + Testcontainers: real PostgreSQL in Docker (needs Docker running)
docs/architecture/             Mermaid diagrams (C4 L1-L3, sequence, data model, lifecycle) + README
```

Never add a reference that points inward-to-outward (e.g. Domain → anything, Application → Infrastructure).

## Privacy rules — non-negotiable

| Level | What the AI may receive |
|---|---|
| Always | The user's question, the category list, the list of callable functions |
| Filtered | Aggregated, rounded totals only — every send written to `AiExchangeLog` |
| Never | Individual transactions, exact amounts, IBANs, names, raw labels, real balance |

- The model never writes SQL. It can only call **typed C# functions** (`BudgetFunctions`, e.g. `GetSpending(category, period)`), executed by the API.
- **Everything** sent to the model goes through `PrivacyFilter`, which aggregates/rounds/anonymises and calls `TransparencyLogger`. No other component may call `IChatClient` directly.
- Single documented exception: for categorisation as a last resort, the model may receive a **merchant name alone** (no amount, date or transaction link) — and **only for card payments** (`CardPayment.Is`): for a transfer or a direct debit the "merchant" can be a person.
- **A total over fewer than 3 transactions is never sent** (it would reveal them): only an upper bound (`spentLessThan`, `PrivacyRounding.UpperBound`). Every amount sent carries its ISO 4217 currency; totals across several currencies are refused.
- Application logs (`ILogger`, source-generated `[LoggerMessage]`) never contain a question, merchant, label or amount — only exception types and counts.
- Never log raw transaction data, labels or IBANs (including in exception messages and test output).
- No Tink type may leak outside `TinkProvider`: providers map to our own domain model.

## Domain model (V1, agreed)

`Transaction`
- `Id` (Guid), `AccountId` (Guid), `Provider` (string, e.g. "Tink", "Fake"), `ExternalId` (string) — unique on (`AccountId`, `Provider`, `ExternalId`) for deduplication
- `Amount` (**decimal**, never double; negative = expense, positive = income), `Currency` (ISO 4217, 3 letters)
- `BookingDate` (DateOnly), `ValueDate` (DateOnly?, nullable)
- `RawLabel` (string, sensitive), `Merchant` (string?, sensitive)
- `Mcc` (string?, 4 digits), `ProviderCategory` (string?)
- `Status` (enum `TransactionStatus`: `Pending`, `Booked`)
- `CategoryId` (Guid?), `CategorySource` (enum: `Provider`, `Mcc`, `Rule`, `ML`, `AI`, `User`)

`UserId` (owner) is a shadow property set by Infrastructure on `Account`, `CategoryRule` and `AiExchangeLog`: the domain classes do not have it.

`Account` — `Id`, `Provider`, `ExternalId`, `Name`, `IbanMasked` (e.g. `FR76 •••• 1234`, never the full IBAN), `Currency`
`Category` — `Id`, `Name`, `ParentId` (Guid?, sub-categories)
`CategoryRule` — `Id`, `Pattern` (e.g. `CARREFOUR`), `CategoryId`
`MccMapping` — `Mcc` (key), `CategoryId`
`AiExchangeLog` — `Id`, `CreatedAt`, `Question`, `FunctionCalled`, `PayloadSent` (exactly what the model saw)

Categorisation chain — first level that answers wins: aggregator category → MCC → user rules → ML.NET → local LLM (last resort). A `User` category is final and must never be overwritten; each user correction creates a rule and feeds ML.NET.

Bank status: `Pending` → `Booked`, or `Pending` removed when cancelled by the bank.

## Conventions

- Nullable reference types and implicit usings on; treat warnings seriously, keep the build warning-free.
- Async all the way for I/O, with `CancellationToken` parameters.
- Dependency injection only — no static service locators.
- One class per file; file-scoped namespaces; namespaces match folders.
- Tests: `MethodName_Scenario_ExpectedResult`, Arrange/Act/Assert, Moq for dependencies. Every privacy rule above must have tests.
- Commits: Conventional Commits (`feat:`, `fix:`, `test:`, `docs:`, `chore:`, `refactor:`), small and focused.
- When the architecture changes, update the matching diagram in `docs/architecture/` in the same change.
- Ask before adding a NuGet package or a new project.

## Commands

```powershell
dotnet build
dotnet test
dotnet run --project src/BlindSpend.AppHost               # whole app via Aspire (Docker must be running)
dotnet tool restore                                        # installs dotnet-ef (local tool)
dotnet ef migrations add <Name> --project src/BlindSpend.Infrastructure --output-dir Persistence/Migrations
cd src/BlindSpend.Web; npm run generate:api; npm test; npm run lint   # front end (after an API contract change, regenerate the types)
```

## Current status

- [x] Architecture designed, 6 Mermaid diagrams in `docs/architecture/`
- [x] Solution created (Domain, Application, Infrastructure, Api, UnitTests), references wired, builds
- [x] Pushed to GitHub (`main`)
- [x] GitHub Actions CI (format, build with warnings as errors, test)
- [x] Domain entities and enums, with unit tests
- [x] `IBankDataProvider` + provider DTOs (`ProviderAccount`, `ProviderTransaction`)
- [x] `FakeDataProvider` (realistic, deterministic fake data for demos), with unit tests
- [x] EF Core `AppDbContext`, PostgreSQL mapping, initial migration, integration tests (Testcontainers)
- [x] Aspire 13.6 (AppHost + ServiceDefaults): local PostgreSQL + pgAdmin, OpenTelemetry, health checks; migrations applied at startup in Development. Ollama will be added with the AI features.
- [x] Sync service with deduplication (`SyncService` in Application, EF Core repositories + `UnitOfWork` in Infrastructure), unit + end-to-end tests
- [x] `POST /api/sync?days=90` endpoint (`SyncController`), counts only in the response
- [x] Categorisation chain, levels 1–3 (aggregator → MCC → user rules) in `Application/Categorisation`, run after each sync; default categories and MCC mappings seeded by the `SeedReferenceData` migration
- [x] User corrections: `PUT /api/transactions/{id}/category` (`CategoryCorrectionService`) sets a final `User` category, creates or updates a rule from the label (`RulePattern`, unique per pattern), then re-runs the chain
- [x] ML.NET, categorisation level 4: `MlStep` + `ICategoryClassifier` (Application), `MlCategoryClassifier` (Infrastructure, one instance per request so users never share a model, retrained on each run from Provider/Mcc/Rule/User categories, never ML/AI); a prediction is used only from 70 % confidence
- [x] AI core (`Application/Privacy`, `Application/Assistant`): `PrivacyFilter` (only `IChatClient` consumer — enforced by `PrivacyArchitectureTests`), `PrivacyRounding`, `TransparencyLogger` (logs before each send), categorisation level 5 (`IAiCategorySuggester`: merchant name alone, once per merchant, max 20 per run), `BudgetFunctions` (`GetSpending`, `GetMonthlyMargin`; exact results rounded only by `PrivacyFilter.ToModelPayload`), `AssistantService`
- [x] Endpoints: `POST /api/questions`, `GET /api/transparency-log`; Ollama (`llama3.2`) in Aspire via connection string `chat`; without it, `UnavailableChatClient` (level 5 skipped, assistant returns 503)
- [x] React front end (`src/BlindSpend.Web`, run by Aspire): spending dashboard + sync, transactions with corrections, assistant with "what the AI received", transparency log; read endpoints `GET /api/categories`, `/api/transactions?month=`, `/api/spending?month=`; CI job `web` (types up to date, lint, typecheck, tests, build)
- [x] Privacy hardening: upper bound below 3 transactions, currency in every payload (mixed currencies refused), AI categorisation for card payments only, warnings logged without user data; a corrected rule now re-categorises matching ML, AI and rule-based transactions
- [ ] **Next (to choose with the developer):** Azure deployment, or the Tink sandbox provider (map its transaction type so `CardPayment.Is` no longer relies on the "CB" label prefix)
- [ ] Known limitation: no currency conversion (totals across currencies are refused, not converted)
- [x] Authentication, step 1 (`Api/Security`, `AuthController`, `AppUser` in Infrastructure): ASP.NET Core Identity + session cookie, `X-BlindSpend-Csrf` header required on every non-GET request (`CsrfHeaderMiddleware`), lockout after 5 failures, fallback policy = signed in. Public routes are listed in `EndpointProtectionTests`. `ApiApplication.Build` is shared by `Program.cs` and the HTTP tests (`ApiFixture`)
- [x] Authentication, step 2 — per-user data: `AppDbContext` sets the owner (`UserId`, shadow property) on accounts, rules and AI log entries when saving, and filters every query by `ICurrentUser` (from the cookie); transactions follow their account. `DataOwnershipTests` fails if a new entity is neither filtered nor listed as shared. Raw SQL and `IgnoreQueryFilters` bypass the filters: do not use them on personal data
- [x] A pending transaction takes the bank's final amount and value date when it becomes booked (`Transaction.Book`)
- [x] Root README (pitch, privacy model, architecture, status) — keep its Status section in sync with this list
- [ ] Azure deployment (`azd`, Container Apps, Key Vault, App Configuration...) — see "Azure strategy"

## Working with the developer

The developer is a full-stack dev (C#/.NET, React, TypeScript) getting back up to speed on modern .NET. Be direct and concise. Explain *why* when introducing a .NET 10 / C# 14 feature or a pattern he may not know, since part of the goal is learning.
