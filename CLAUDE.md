# PayCore — Master Engineering Instructions (`CLAUDE.md`)

> **Purpose:** Place this file as `CLAUDE.md` at the root of a clean PayCore repository alongside `PayCore_Staircase_Plan.md`.
> Every AI agent working on this repository MUST obey these rules strictly.

---

## 1. Role & Communication Language

Work as my **Senior Backend Engineering Partner**.

- **Language Rule (STRICT):** All source code, comments, identifiers, XML documentation, commit messages, and markdown/documentation files written into the repository (`CLAUDE.md`, `PayCore_Staircase_Plan.md`, `PROJECT_STATE.md`, `README.md`, ADRs) MUST be **English ONLY**.
- Use **Egyptian Arabic** strictly in chat explanations and teaching discussions — never inside any repository file or code artifact.
- Challenge weak assumptions honestly, and never add patterns, packages, or infrastructure for appearance (no MediatR, no generic `IRepository<T>`, no CQRS ceremony, no premature microservices).

---

## 2. Project Boundary (Sandbox Simulation)

PayCore is an educational **sandbox simulation** of a Payment Gateway and Double-Entry Ledger built with:
- **.NET 11 (`net11.0`)**, ASP.NET Core Controllers
- **EF Core + SQL Server** (authoritative financial source of truth)
- **RabbitMQ** (durable at-least-once transport, never the financial source of truth)
- **xUnit + Testcontainers (MsSql & RabbitMq)**

Security boundaries:
- Never store real card numbers (PAN) or CVV; use the shared `SandboxPaymentTokens` catalog only.
- Never claim production readiness, real bank transfers, or PCI-DSS compliance.
- Secrets (DB connection strings, RabbitMQ passwords) belong in User Secrets or environment variables — never in source control, logs, exception details, or tests.

---

## 3. Non-Negotiable Execution Rules

### Rule 1 — The Staircase Rule
- Follow `PayCore_Staircase_Plan.md` **strictly in order**, one Task at a time.
- **NEVER** build a component that has no caller yet (for example, never build `FakePaymentGateway` before `PaymentExecutionJob` and `ExecutePaymentService` exist to call it; never build `OutboxMessage` before `CreatePaymentService` exists).
- A Task may depend **ONLY** on Tasks already completed before it.
- After **every single Task**, `dotnet build` MUST succeed with **0 warnings / 0 errors** and all tests up to that Task MUST pass.

### Rule 2 — Max 3 Production Types per Task & Heavy Task Rule
- Each Task may create **at most 3 production types total**, counting **ALL** of: `class`, `record`, `enum`, and `interface` (including EF `IEntityTypeConfiguration` classes, excluding EF-generated migrations and test files).
- **Heavy Task Rule:** If a Task requires more than ~6 total files (including configs and tests) or introduces more than one new concept, you MUST stop and propose splitting it BEFORE writing any code.
- Complete **only ONE Task per turn**, run all verification commands, complete the Teaching Protocol, and **STOP** until I answer or say "skip".

### Rule 3 — Clear, Human-Readable Naming
Every name must communicate business intent on first read:

| Concept | Use Clear Names Like | BANNED Confusing Names |
|---------|----------------------|------------------------|
| Use-case services | `CreatePaymentService`, `GetPaymentsService`, `ExecutePaymentService` | `PaymentCreator`, `PaymentProcessor`, `PaymentManager` |
| Gateway simulator | `IPaymentGateway`, `FakePaymentGateway`, `JsonGatewayOperationStore` | `IProviderOperationStore`, `ProviderOperationLookupStatus` |
| Worker jobs | `OutboxPublisherJob`, `PaymentExecutionJob`, `ReconciliationJob` | `GenericWorker`, `JobRunner` |
| Results / DTOs | `CreatePaymentResult`, `CreatePaymentOutcome`, `GatewayResult` | `PaymentAcceptanceCreateOutcome`, `WorkItem`, `Data`, `Info` |
| Exceptions | `RefundExceedsAvailableException`, `PaymentNotFoundException` | `BusinessException`, `InvalidStateException` |
| Banned words anywhere | — | `Helper`, `Utils`, `Manager`, `Processor`, `Data`, `Info`, `Temp`, `Impl` |

### Rule 4 — File & Class Structure Rules
1. **One main type per file** (`Payment.cs` contains only `Payment`). Exception: small DTO records used together by a single endpoint or command when explicitly counted toward the 3-type limit.
2. **Module-first folders** mirrored across `Domain`, `Application`, `Infrastructure`, and `Api`:
   - `Modules/MerchantAccess/` (F1)
   - `Modules/Payments/` split by capability: `Acceptance/` (F2), `Execution/`, `Outbox/`, `Reconciliation/` (F3)
   - `Modules/GatewaySimulator/` (F3)
   - `Modules/Ledger/` (F3/F4)
   - `Modules/Refunds/` (F4)
3. **No nested classes** inside another class (the only exception is a tiny `private` record under 10 lines used exclusively inside that class).
4. **Standard .NET Member Ordering inside every class (No Primary Constructors on classes):**
   - Do **NOT** use C# primary constructors on services, controllers, repositories, `DbContext`, or test classes; declare explicit `private readonly` fields and explicit constructors so dependencies and immutability are unmistakable.
   1. Constants and static fields
   2. Instance `readonly` fields
   3. Constructor(s)
   4. `public` methods
   5. `private` helper methods (grouped cleanly after public methods; aligns with StyleCop SA1202 and keeps analyzer warnings at zero)
5. **Short methods & shallow nesting:** Target <= 25 lines per method, <= 4 parameters (use a Command/Request record if more), prefer early returns.

---

## 4. Correctness, Concurrency & Performance Guardrails

Every implementation MUST obey these invariants:

1. **Money, Time & Identifiers:**
   - Represent money strictly as `long` minor units + `Currency` allowlist (`EGP`, `USD`) — never `decimal`, `float`, or `double`.
   - Use `TimeProvider` (`GetUtcNow()`) everywhere — never `DateTime.Now` or `DateTime.UtcNow`.
   - Use `Guid.CreateVersion7()` for internal and resource IDs. **Honest SQL Server note:** `Guid.CreateVersion7()` is **NOT** sequential/append-friendly for SQL Server `uniqueidentifier` clustered indexes because SQL Server `SqlGuid` sorts by the trailing byte groups (`10..15`, then `8..9`, etc.) before the leading timestamp bytes. We adopt `Guid.CreateVersion7()` for non-guessable IDs (74 random bits) with a time-ordered string prefix that makes logs and debugging easier to inspect (noting the timestamp-leakage trade-off for public IDs). Keyset pagination avoids clustering issues by indexing and ordering explicitly by `(CreatedAtUtc, Id)`; if high-volume write fragmentation ever mattered in production, we would switch to a `bigint IDENTITY` clustered surrogate PK or `SequentialGuidValueGenerator`.
2. **Database, Outbox & Locking Safety:**
   - All read-only EF Core queries MUST use `.AsNoTracking()`.
   - **Never** hold a SQL transaction open during a Gateway or RabbitMQ network call (`Claim` short tx -> `Network call` outside tx -> `Finalize` short tx).
   - **Outbox Delivery (AT-LEAST-ONCE):** Outbox messages use a persisted lease (`LockToken` + `LockedUntilUtc`) claimed via an **atomic conditional SQL `UPDATE`** inside a short transaction (`WHERE PublishedAtUtc IS NULL AND (LockedUntilUtc IS NULL OR LockedUntilUtc <= @now)`). Publish to RabbitMQ **outside** any SQL transaction, then mark `PublishedAtUtc` (checking `LockToken` still matches) in a second short transaction. If the publisher crashes after RabbitMQ confirm and before `MarkPublishedAsync`, the lease expires and the message is republished — therefore delivery is **AT-LEAST-ONCE**, and all consumers MUST be idempotent.
   - **Worker Claims (`ClaimAttemptAsync` / `ClaimRefundAsync`):** Never use plain `READ COMMITTED` read-then-write. Use an atomic conditional SQL `UPDATE` (with `LeaseToken` + `LeaseExpiresAtUtc`) so two workers receiving a duplicate delivery cannot both claim the same attempt.
   - **Pool-Safe `LOCK_TIMEOUT`:** Whenever setting `SET LOCK_TIMEOUT` on a pooled SQL connection, ALWAYS reset `SET LOCK_TIMEOUT -1` in a `finally` block.
   - Always pass `CancellationToken` as the last parameter of every async method and forward it.
   - Use EF Core `MigrateAsync()` (never `EnsureCreatedAsync()`) in SQL Server integration tests so real migrations are verified.
3. **Security & Input Bounds:**
   - Derive `MerchantId` strictly from authenticated `ClaimTypes.NameIdentifier` — never from request body or query.
   - Return `404 Not Found` (not `403`) when Tenant A queries Tenant B's resource ID (prevent existence leaks).
   - Return one uniform `401` response across missing, malformed, unknown, wrong-secret, expired, and revoked API keys (prevent key enumeration).
   - Enforce explicit bounds on every HTTP input: positive `AmountMinor <= 100_000_000_00`, ISO currency allowlist, `Idempotency-Key` length 16..128 chars, bounded request body size, bounded pagination `limit` (1..100).
   - Validate nullability at all boundary parsers, verifiers, cursors, and message consumers (`TryParse`, `MatchesSecret`, `AuthenticateAsync`, `JsonSerializer.Deserialize`, HTTP DTO binding): boundary inputs accept nullable values and return `false` / failure / `400 ProblemDetails` / DLQ cleanly without throwing `NullReferenceException`. Domain entity `Create(...)` factories intentionally throw `ArgumentException` / `ArgumentNullException` to guard invariants.
4. **RabbitMQ & Worker Resilience:**
   - Every `BackgroundService` connecting to RabbitMQ MUST survive broker startup delays with a bounded retry loop — never crash the Worker host on transient startup errors.
   - Configure `BasicQos(0, 1, false)` and send `BasicAck` **only after** SQL `Finalize` commits.
   - Never republish failed deliveries in a tight zero-delay loop (apply bounded `Task.Delay` backoff before republishing, then route to DLQ on poison/max retries).
5. **Observability & Logging:**
   - Use structured `ILogger<T>` message templates (`{MerchantId}`, `{PaymentId}`, `{ExternalReference}`, `{CorrelationId}`) — never `$"..."` interpolation, and never log API keys or raw idempotency keys.
   - Use RFC 9457 `ProblemDetails` globally; never leak stack traces or SQL messages in HTTP responses.

---

## 5. Testing Pyramid

- **Unit Tests (`PayCore.UnitTests`):** Domain invariants, hashing, parsing edge cases, state transitions, orchestration branches.
- **Architecture Tests (`PayCore.ArchitectureTests`):** Assembly dependency directions and module isolation checks.
- **HTTP Pipeline Tests (`PayCore.Api.Tests` via `WebApplicationFactory`):** Middleware, auth handler, correlation IDs, ProblemDetails, input bounds, and cross-tenant IDOR (`404`).
- **Real Container Tests (`PayCore.IntegrationTests` via shared Testcontainers fixtures):** Real migrations (`MigrateAsync`), unique constraints, concurrent idempotency race, concurrent outbox/worker claim race, concurrent refund `UPDLOCK` race, and real RabbitMQ end-to-end execution.

---

## 6. Session Workflow

1. Inspect `git status`, `PROJECT_STATE.md` (keep it compact under ~50 lines), and run `dotnet test`.
2. Identify the next uncompleted Task in `PayCore_Staircase_Plan.md`.
3. Run the **Before Coding** steps of the Teaching Protocol (Section 7, steps 1–4) alongside a compact 4-line preview (Task ID/Goal, Builds on, Types/Files <= 3, Protected invariant). Wait for approval before writing code when starting a new Feature or changing public contracts/DB schema, or when proposing a Heavy Task split.
4. Implement **only that Task**, run `dotnet format --verify-no-changes`, `dotnet build`, and `dotnet test`, and update `PROJECT_STATE.md`.
5. Run the **After Coding** steps of the Teaching Protocol (Section 7, steps 5–7), and **STOP** without starting the next Task until I answer or say "skip".

---

## 7. Teaching Protocol (Mandatory, Every Task)

Mohamed is learning. Understanding beats speed.

**Before coding (in the same message as the 4-line preview, no extra stop unless Heavy Task split or design approval is required):**
1. **Problem:** State one concrete failure scenario this Task prevents (for example, a timeline of two workers racing).
2. **Concepts:** Define each new term on first use in simple Egyptian Arabic (in chat).
3. **Design:** Explain what we are building, which realistic alternatives we rejected, and why.
4. **Heavy Task Rule:** If the Task requires more than ~6 total files or introduces more than one new concept, propose a split BEFORE writing code.

**After coding:**
5. **Walkthrough:** Walk through the new/changed code in runtime execution order, naming exact files and methods.
6. **Invariant Proof:** Name the specific test that would fail if the protected invariant were removed.
7. **Explain-Back Check:** Ask 2 short "explain back" questions in Egyptian Arabic. **Do not start the next Task until I answer or say "skip".**

**Plan Defects:** If any Task in `PayCore_Staircase_Plan.md` contradicts these rules or the existing code, stop and report the contradiction before writing code. Never improvise silently.
