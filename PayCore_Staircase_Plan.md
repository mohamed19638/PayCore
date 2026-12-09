# PayCore — The Staircase Plan (Revised Edition)

> **Golden Rule:** Every Task below depends **ONLY** on Tasks above it.
> Every Task introduces **at most 3 production types total** (counting `class`, `record`, `enum`, and `interface`, including EF configurations, excluding EF-generated migrations and test files; Heavy Task rule: <= ~6 total files per Task) and leaves `dotnet build` and `dotnet test` **green**.

---

## Feature 0 — Foundation

### Task 0.1 — Solution, SDK & Clean Architecture Skeleton
- **Builds on:** Nothing (starting point).
- **Teaching focus:** Clean Architecture dependency direction (why Domain depends on nothing and Hosts sit at the outer edge).
- **Production types (0):** Solution/project setup + minimal `Program.cs` top-level endpoint (`GET /health/live`) + request size limit.
- **Test/Infra files:** `global.json` (pinned to installed stable `.NET 11` SDK), `Directory.Build.props` (`net11.0`, `Nullable=enable`, deterministic build, analyzers), `.editorconfig`, `.gitignore`, 4 `src/` projects (`Domain`, `Application`, `Infrastructure`, `Api` — no `Worker` yet), 4 `tests/` projects (`UnitTests`, `ArchitectureTests`, `Api.Tests`, `IntegrationTests`), `DependencyDirectionTests.cs`.
- **Verify:** `dotnet build` succeeds (0 warnings) and `GET /health/live` returns `200 OK`.

### Task 0.2 — Empty Database Context & Readiness Probe
- **Builds on:** Task 0.1.
- **Teaching focus:** Liveness vs Readiness probes (why `/health/live` avoids DB calls while `/health/ready` checks PostgreSQL).
- **Production types (2):**
  1. `AppDbContext` (class: empty EF Core `DbContext` configured with PostgreSQL through Npgsql).
  2. `AppDbContextFactory` (class: design-time factory reading `PAYCORE_CONNECTION` env var for `dotnet ef`).
- **Update:** Register `/health/ready` SQL probe in `Program.cs`.
- **Verify:** `dotnet build` succeeds; `/health/live` returns `200`; `/health/ready` returns `503` without PostgreSQL and `200` with PostgreSQL.

### Task 0.3 — Shared PostgreSQL Testcontainers Fixture
- **Builds on:** Task 0.2.
- **Teaching focus:** Container lifecycle in integration tests (starting one PostgreSQL 17 container via xUnit `ICollectionFixture`, disabling parallel tests in the collection, and resetting the `public` schema before each test).
- **Production types (0):** Test infrastructure only (`PostgreSqlFixture` and `PostgreSqlTestGroup` in `PayCore.IntegrationTests`, sharing one container).
- **Verify:** `dotnet test` starts the shared PostgreSQL container once and verifies connectivity without per-class container restarts.

---

## Feature 1 — Merchant Access & Tenant Isolation

### Task 1.1 — Merchant & ApiKey Domain Models
- **Builds on:** Task 0.1.
- **Teaching focus:** Separating a non-secret key selector from a hashed high-entropy secret (`SHA-256` + constant-time `FixedTimeEquals` vs slow password hashing).
- **Production types (3):**
  1. `Merchant` (class: `Id` via `Guid.CreateVersion7()`, `Name` 1..100 chars, `IsActive`, `CreatedAtUtc`, `Deactivate()`).
  2. `ApiKey` (class: `Id`, `MerchantId`, `KeyId`, `SecretHash`, `IsRevoked`, `ExpiresAtUtc`, `CreatedAtUtc`, `IsUsableAt(now)`, `Revoke(now)`).
  3. `ApiKeyHasher` (static class: generates `pk_sandbox_<16HexKeyId>_<64HexSecret>` using lowercase hex `[0-9a-f]` so `_` never appears in `KeyId` or `Secret`; `TryParse(string? rawApiKey, ...)` and `MatchesSecret(byte[]? expectedHash, byte[]? candidateHash)` are strictly null-safe and return `false` without throwing; computes `SHA-256`; compares bytes with `CryptographicOperations.FixedTimeEquals`).
- **Verify:** Unit tests cover key generation, parsing edge cases (null/whitespace, extra `_`, missing segments, wrong prefix, non-hex characters), null hash comparisons returning `false`, hash match, wrong secret rejection, exact-boundary expiry, and revocation.

### Task 1.2 — Merchant & ApiKey PostgreSQL Schema
- **Builds on:** Task 0.2, Task 0.3, Task 1.1.
- **Teaching focus:** Database-enforced uniqueness and foreign-key ownership (`KeyId` unique index and restricted FK to `Merchant`).
- **Production types (2):**
  1. `MerchantConfiguration` (class: EF configuration).
  2. `ApiKeyConfiguration` (class: unique index on `KeyId`, restricted FK to `Merchant`).
- **Update:** Add `DbSet<Merchant>` & `DbSet<ApiKey>` to `AppDbContext` + generate migration `InitialMerchantAccess`.
- **Verify:** Shared PostgreSQL integration test runs `MigrateAsync()` and verifies schema creation without errors.

### Task 1.3 — Merchant Repository
- **Builds on:** Task 1.2.
- **Teaching focus:** Read-only `AsNoTracking()` queries vs atomic single-transaction creation of two related entities (`Merchant` + `ApiKey`).
- **Production types (2):**
  1. `IMerchantRepository` (interface: read `Merchant` & `ApiKey`, atomic `CreateMerchantWithKeyAsync`, `UpdateApiKeyAsync`).
  2. `SqlMerchantRepository` (class: implements `IMerchantRepository`; read paths use `.AsNoTracking()`).
- **Verify:** Shared PostgreSQL integration test saves Merchant + ApiKey atomically and proves duplicate `KeyId` is rejected by the PostgreSQL unique constraint.

### Task 1.4 — Register Merchant Application Service
- **Builds on:** Task 1.1, Task 1.3.
- **Teaching focus:** One-time secret reveal at provisioning (returning the raw secret to the caller while persisting only the SHA-256 hash).
- **Production types (3):**
  1. `RegisterMerchantCommand` (record: `Name`, optional `ExpiresAtUtc`).
  2. `RegisterMerchantResult` (record: `MerchantId`, `ApiKeyId`, `KeyId`, `RawApiKey`).
  3. `RegisterMerchantService` (class: creates `Merchant` + `ApiKey`, persists atomically via `IMerchantRepository`, returns raw key once).
- **Verify:** Unit tests prove raw key is returned once and only `SecretHash` is passed to the repository.

### Task 1.5 — Sandbox Merchant Registration Endpoint (Dev-Only)
- **Builds on:** Task 1.4.
- **Teaching focus:** Environment gating (exposing sandbox bootstrap endpoints strictly in Development).
- **Production types (3):**
  1. `RegisterMerchantHttpRequest` (record).
  2. `RegisterMerchantHttpResponse` (record).
  3. `SandboxMerchantsController` (class: `POST /internal/sandbox/merchants`, enabled in Development only).
- **Verify:** `WebApplicationFactory` test confirms `201 Created`, raw key returned once, `SecretHash` absent from response, and endpoint unavailable outside Development.

### Task 1.6 — API Key Authentication
- **Builds on:** Task 1.1, Task 1.3.
- **Teaching focus:** Preventing key enumeration (uniform `401` across malformed, missing, unknown, wrong-secret, expired, and revoked keys) and deriving `MerchantId` strictly from auth claims.
- **Production types (3):**
  1. `AuthenticateApiKeyResult` (record: `Succeeded`, `MerchantId`).
  2. `AuthenticateApiKeyService` (class: accepts `string? rawApiKey`, returns `Failure` without throwing on null/malformed keys, loads key + merchant with `AsNoTracking()`, checks `IsUsableAt`, `MatchesSecret`, and `Merchant.IsActive`).
  3. `ApiKeyAuthHandler` (class: ASP.NET Core `AuthenticationHandler` issuing `ClaimTypes.NameIdentifier = MerchantId` or uniform `401`).
- **Verify:** HTTP pipeline tests prove missing, malformed, unknown `KeyId`, wrong secret, expired, and revoked keys all return identical `401` responses.

### Task 1.7 — API Key Revocation
- **Builds on:** Task 1.6.
- **Teaching focus:** Tenant-scoped credential lifecycle (Merchant A cannot revoke Merchant B's API key).
- **Production types (3):**
  1. `RevokeApiKeyHttpRequest` (record: `KeyId`).
  2. `RevokeApiKeyService` (class: verifies `KeyId` belongs to authenticated `MerchantId`, revokes with `TimeProvider`, persists update).
  3. `ApiKeysController` (class: `[Authorize]`, `POST /v1/api-keys/revoke`, returns `404` if key does not exist or belongs to another merchant).
- **Verify:** HTTP pipeline tests prove revoking a key immediately causes subsequent requests with that key to fail with `401`, and cross-tenant revoke returns `404`.

---

## Feature 2 — Payment Acceptance & Idempotency

### Task 2.1 — Money Value Object & Sandbox Payment Tokens
- **Builds on:** Task 1.1.
- **Teaching focus:** Integer minor units for money (preventing floating-point rounding bugs) and shared sandbox token definitions.
- **Production types (2):**
  1. `Money` (readonly record struct: `long AmountMinor`, `string Currency`; enforces `0 < AmountMinor <= 100_000_000_00` and allowlist `EGP` / `USD`).
  2. `SandboxPaymentTokens` (static class: single source of truth constants `Approved`, `Decline`, `TransientBefore`, `TimeoutBefore`, `TimeoutAfter`, `Invalid`, plus `IsAllowedSandboxToken`).
- **Verify:** Unit tests cover valid money creation, zero/negative/ceiling rejection, unsupported currency rejection, and token allowlist checks.

### Task 2.2 — Payment Domain Entity
- **Builds on:** Task 2.1.
- **Teaching focus:** Rich domain state guards (explicit status transitions vs anemic public setters).
- **Production types (2):**
  1. `PaymentStatus` (enum: `Pending`, `Processing`, `Succeeded`, `Failed`).
  2. `Payment` (class: `Id` via `Guid.CreateVersion7()`, `MerchantId`, `Amount`, `PaymentToken`, `Status`, `CreatedAtUtc`, `UpdatedAtUtc`, factory `Create(...)` rejecting `tok_sandbox_invalid` and invalid prefixes, plus guarded state transition methods).
- **Verify:** Unit tests cover valid creation, `tok_sandbox_invalid` rejection, and invalid state transition guards.

### Task 2.3 — Idempotency Record & Canonical Request Hashing
- **Builds on:** Task 2.2.
- **Teaching focus:** Request fingerprinting (preventing `ValueTuple` JSON `"{}"` serialization bugs, null crashes, and delimiter collisions).
- **Production types (3):**
  1. `IdempotencyOperationScope` (enum: `CreatePayment`, `CreateRefund`).
  2. `IdempotencyRecord` (class: `Id`, `MerchantId`, `OperationScope`, `KeyHash`, `RequestHash`, `ResourceId`, `CreatedAtUtc`).
  3. `RequestHasher` (static class: validates `Idempotency-Key` length 16..128 chars, hashes key with `SHA-256`, and computes `SHA-256` over a dedicated canonical record with explicit named properties — never `ValueTuple` — serialized via `JsonSerializer` with null checks before normalization).
- **Verify:** Unit tests prove null fields throw `ArgumentException` (never `NullReferenceException`), identical requests match, and changing any single field (amount, currency, or token) produces a different hash.

### Task 2.4 — Payment & Idempotency PostgreSQL Schema
- **Builds on:** Task 1.2, Task 2.2, Task 2.3.
- **Teaching focus:** Composite indexes for keyset pagination `(MerchantId, CreatedAtUtc, Id)` and unique constraints as the authority for idempotency.
- **Production types (2):**
  1. `PaymentConfiguration` (class: FK to `Merchant`, maps `Money` columns `AmountMinor` & `Currency`, composite index `(MerchantId, CreatedAtUtc, Id)`).
  2. `IdempotencyRecordConfiguration` (class: unique index on `(MerchantId, OperationScope, KeyHash)`).
- **Update:** Add `DbSets` to `AppDbContext` + generate migration `AddPaymentAcceptance`.
- **Verify:** Shared PostgreSQL integration test runs `MigrateAsync()` cleanly.

### Task 2.5 — Payment Acceptance Repository
- **Builds on:** Task 1.3, Task 2.4.
- **Teaching focus:** Handling concurrent duplicate inserts safely (catching PostgreSQL unique violations by SQLSTATE `23505` and explicitly rolling back the failed transaction).
- **Production types (3):**
  1. `PaymentInsertOutcome` (enum: `Inserted`, `DuplicateKey`).
  2. `IPaymentAcceptanceRepository` (interface: `FindIdempotencyRecordAsync`, `InsertPaymentWithIdempotencyAsync`, `FindPaymentAsync`, `ListPaymentsCursorAsync`).
  3. `SqlPaymentAcceptanceRepository` (class: atomic transaction, explicit `RollbackAsync` on the named idempotency constraint's PostgreSQL unique violation, `.AsNoTracking()` + `MerchantId` filter on all reads, keyset pagination ordered by `(CreatedAtUtc, Id)`).
- **Verify:** Shared PostgreSQL integration test fires 2 parallel inserts with the same key and proves **only 1 Payment** is persisted while the second returns `DuplicateKey`.

### Task 2.6 — Create Payment Application Service
- **Builds on:** Task 2.3, Task 2.5.
- **Teaching focus:** Idempotency outcomes (`Created` vs `Replayed` vs `Conflict`) and recovering from a concurrent duplicate race without returning `500`.
- **Production types (3):**
  1. `CreatePaymentOutcome` (enum: `Created`, `Replayed`, `Conflict`).
  2. `CreatePaymentResult` (record: `CreatePaymentOutcome Outcome`, `Payment? Payment`).
  3. `CreatePaymentService` (class: `CreateAsync(Guid merchantId, Money amount, string paymentToken, string idempotencyKey, CancellationToken ct)` — validates inputs, checks existing record, inserts, and on `DuplicateKey` re-reads to return `Replayed` or `Conflict`).
- **Verify:** Unit tests cover new creation, same-request replay, changed-request conflict, and concurrent `DuplicateKey` race recovery.

### Task 2.7 — Get & List Payments Application Service
- **Builds on:** Task 2.5.
- **Teaching focus:** Keyset cursor pagination (why `(CreatedAtUtc, Id)` avoids shifted pages and deep-offset scans compared to `OFFSET/LIMIT`).
- **Production types (2):**
  1. `PaymentPage` (record: `IReadOnlyList<Payment> Items`, `string? NextCursor`, `bool HasMore`).
  2. `GetPaymentsService` (class: `GetByIdAsync` + cursor-based `ListAsync(Guid merchantId, string? cursor, int limit, ...)` treating null/blank cursor as first page and invalid cursor as validation error without `500`, `limit` 1..100, always merchant-scoped).
- **Verify:** Unit tests cover empty results, page boundary (`HasMore`), invalid cursor rejection, and out-of-range limit rejection.

### Task 2.8 — Correlation ID & Global Exception Middleware
- **Builds on:** Task 0.1.
- **Teaching focus:** Safe diagnostics without data leaks (`X-Correlation-ID` validation + RFC 9457 `ProblemDetails` hiding internal SQL/stack details).
- **Production types (2):**
  1. `CorrelationIdMiddleware` (class: validates caller header `[A-Za-z0-9._-]` max 128 chars or generates one, echoes header, pushes logging scope).
  2. `GlobalExceptionHandler` (class: `IExceptionHandler` mapping unhandled exceptions to safe RFC 9457 `ProblemDetails` with `correlationId`).
- **Verify:** HTTP pipeline tests prove valid correlation echo, invalid header replacement, and `500 ProblemDetails` with no exception stack leak.

### Task 2.9 — Create & Get Single Payment Endpoints
- **Builds on:** Task 1.6, Task 2.6, Task 2.7, Task 2.8.
- **Teaching focus:** Tenant isolation (`404` instead of `403` to avoid IDOR existence leaks) and HTTP status semantics (`202` vs `200 + Idempotency-Replayed` vs `409`).
- **Production types (3):**
  1. `CreatePaymentHttpRequest` (record).
  2. `PaymentHttpResponse` (record).
  3. `PaymentsController` (class: `[Authorize]`, reads `MerchantId` strictly from `User` claims, `POST /v1/payments`, `GET /v1/payments/{id}`).
- **Verify:** `WebApplicationFactory` tests prove `202 Accepted`, `200 OK` replay with `Idempotency-Replayed: true`, `409 Conflict`, `400` on `null` fields, `401` unauthenticated, and **`404` when Merchant B queries Merchant A's known `PaymentId`**.

### Task 2.10 — List Payments Endpoint
- **Builds on:** Task 2.7, Task 2.9.
- **Teaching focus:** Exposing cursor pagination cleanly in HTTP responses.
- **Production types (1):**
  1. `PaymentListHttpResponse` (record: `Items`, `NextCursor`, `HasMore`).
- **Update:** Add `[HttpGet] ListAsync` to `PaymentsController`.
- **Verify:** `WebApplicationFactory` tests prove multi-page keyset traversal returns all items without duplicates or skips, strictly scoped to the authenticated Merchant.

---

## Feature 3 — Background Execution, Gateway Simulator, Recovery & Ledger

> Strict Flow-First order: **Acceptance Trigger -> Outbox -> RabbitMQ -> Worker Claim -> Execute Service -> Consumer -> FakeGateway -> Ledger -> Reconciliation**.

### Task 3.1 — PaymentAttempt Domain & PostgreSQL Schema
- **Builds on:** Task 2.4.
- **Teaching focus:** Separating the business resource (`Payment`) from execution attempts (`PaymentAttempt`) so `ExternalReference` never changes across retries or timeouts.
- **Production types (3):**
  1. `PaymentAttemptStatus` (enum: `Pending`, `Processing`, `NeedsCheck`, `Succeeded`, `Failed`).
  2. `PaymentAttempt` (class: `Id`, `PaymentId`, `MerchantId`, `ExternalReference`, `Status`, `RetryCount`, `LeaseToken`, `LeaseExpiresAtUtc`, `FailureReason`, with guarded state transitions).
  3. `PaymentAttemptConfiguration` (class: unique index on `ExternalReference`, unique index on `PaymentId`, composite index `(Status, LeaseExpiresAtUtc, RetryCount)`).
- **Update:** Add `DbSet<PaymentAttempt>` to `AppDbContext` + migration `AddPaymentAttempts`.
- **Verify:** Unit tests prove terminal-state guards and `ExternalReference` preservation; PostgreSQL integration test runs `MigrateAsync()`.

### Task 3.2 — Outbox Table & Atomic Trigger in `CreatePaymentService`
- **Builds on:** Task 2.6, Task 3.1.
- **Teaching focus:** The Transactional Outbox pattern (why `Payment`, `PaymentAttempt`, and `OutboxMessage` must commit in one atomic PostgreSQL transaction, with `LockToken`/`LockedUntilUtc` ready for lease-based publishing).
- **Production types (3):**
  1. `OutboxMessage` (class: `Id`, `EventType`, `RoutingKey`, `PayloadJson`, `CreatedAtUtc`, `LockToken`, `LockedUntilUtc`, `PublishedAtUtc`, `AttemptCount`, `LastError`).
  2. `PaymentExecutionRequested` (record: `PaymentId`, `MerchantId`, `AttemptId`, `ExternalReference`, `AmountMinor`, `Currency`, `PaymentToken`).
  3. `OutboxMessageConfiguration` (class: filtered index on `(PublishedAtUtc, LockedUntilUtc, CreatedAtUtc) WHERE PublishedAtUtc IS NULL`).
- **Update:** Add migration `AddOutboxMessages` and update `CreatePaymentService` & `SqlPaymentAcceptanceRepository` to persist `Payment` + `IdempotencyRecord` + `PaymentAttempt` (`ExternalReference = $"pay-{payment.Id:N}"`) + `OutboxMessage("ExecutePayment", "payments.execute", ...)` atomically in 1 PostgreSQL transaction.
- **Verify:** PostgreSQL integration test proves all 4 rows commit together on acceptance and roll back completely on duplicate-key conflict.

### Task 3.3 — RabbitMQ Options, Topology & Publisher Contract
- **Builds on:** Task 3.2.
- **Teaching focus:** Durable messaging topology (durable direct exchanges, durable queues, DLX/DLQ wiring) and separating the Application publish port from RabbitMQ infrastructure.
- **Production types (3):**
  1. `RabbitMqOptions` (class: host, port, credentials, exchange, payment queue/DLQ, max retries, retry backoff ms).
  2. `RabbitMqTopology` (static class: reusable helper declaring durable direct exchange, main queue with DLX, and dead-letter queue).
  3. `IExecutionMessagePublisher` (interface in Application: `PublishAsync(string eventType, string routingKey, string payloadJson, Guid messageId, CancellationToken ct)`).
- **Verify:** Build passes; options validation rejects missing/invalid broker settings.

### Task 3.4 — RabbitMQ Publisher & Shared RabbitMQ Container Fixture
- **Builds on:** Task 3.3.
- **Teaching focus:** Publisher confirms + `mandatory: true` routing (proving a message actually reached a queue, while still not guaranteeing at-most-once without consumer idempotency).
- **Production types (1):**
  1. `RabbitMqPublisher` (class: implements `IExecutionMessagePublisher` with `persistent = true`, `mandatory = true`, publisher confirms, thread-safe channel lifecycle).
- **Test/Infra files:** `RabbitMqFixture` and `RabbitMqCollection` (shared `Testcontainers.RabbitMq` container started once per test run in `PayCore.IntegrationTests`).
- **Verify:** Integration test publishes a message via `RabbitMqPublisher` and verifies it arrives in the RabbitMQ queue.

### Task 3.5 — Outbox Repository (Lease-Based At-Least-Once Claim)
- **Builds on:** Task 3.2.
- **Teaching focus:** Lease-based Outbox claiming without holding SQL transactions open during network calls — and why delivery is strictly **AT-LEAST-ONCE**.
- **Production types (3):**
  1. `OutboxBatchItem` (record: `Id`, `EventType`, `RoutingKey`, `PayloadJson`, `LockToken`).
  2. `IOutboxRepository` (interface: `ClaimBatchAsync`, `MarkPublishedAsync`, `RecordFailureAsync`).
  3. `SqlOutboxRepository` (class: claims unpublished rows in one PostgreSQL statement using a CTE, `FOR UPDATE SKIP LOCKED`, and an update that sets `LockToken` and `LockedUntilUtc`; `MarkPublishedAsync` updates `PublishedAtUtc` only when `LockToken` still matches; `RecordFailureAsync` releases the lock and increments `AttemptCount`).
- **Verify:** PostgreSQL integration tests prove: (a) two parallel workers calling `ClaimBatchAsync` receive disjoint batches, and (b) when a crashed worker's `LockedUntilUtc` expires, a second worker successfully re-claims and publishes the message.

### Task 3.6 — Worker Host & Outbox Publisher Job
- **Builds on:** Task 3.4, Task 3.5.
- **Teaching focus:** Separating short PostgreSQL claim/commit transactions from external RabbitMQ network calls inside a background worker.
- **Production types (1 + new host project):**
  - Add `PayCore.Worker` project to `PayCore.slnx` (`Program.cs`).
  1. `OutboxPublisherJob` (class: `BackgroundService` polling every 1s -> short `ClaimBatchAsync` tx -> `IExecutionMessagePublisher.PublishAsync` **outside** any SQL tx -> short `MarkPublishedAsync` tx; catches broker failures without crashing host).
- **Database startup:** Keep migration ownership singular. In the current development setup the API applies migrations; the Worker assumes the schema is already current and must not run a competing startup migration.
- **Verify:** Tests prove unpublished outbox rows are published and marked published; simulated broker error leaves row unpublished, increments `AttemptCount`, and releases the lock cleanly.

### Task 3.7 — Gateway Contract (`IPaymentGateway`)
- **Builds on:** Task 3.1.
- **Teaching focus:** Designing an external gateway contract around outcome ambiguity (`Approved`, `Declined`, `RetryableFailure`, `Ambiguous`, `Conflict`) instead of naive boolean `true/false`.
- **Production types (3):**
  1. `GatewayOutcome` (enum: `Approved`, `Declined`, `RetryableFailure`, `Ambiguous`, `Conflict`).
  2. `GatewayResult` (record: `GatewayOutcome Outcome`, `string ExternalReference`, `bool IsReplay`, `int SideEffectCount`).
  3. `IPaymentGateway` (interface: `ChargeAsync(externalRef, amountMinor, currency, paymentToken, ct)` and `CheckStatusAsync(externalRef, ct)`). *(Contract only — simulator follows after the Worker caller is built!)*
- **Verify:** `dotnet build` passes cleanly with 0 warnings.

### Task 3.8 — Race-Safe Payment Claim Repository
- **Builds on:** Task 3.1, Task 3.7.
- **Teaching focus:** Atomic conditional PostgreSQL updates for Worker claims (why `READ COMMITTED` read-then-write allows two workers to double-charge a customer).
- **Production types (3):**
  1. `ClaimedPaymentExecution` (record: `PaymentId`, `MerchantId`, `AttemptId`, `ExternalReference`, `AmountMinor`, `Currency`, `PaymentToken`, `LeaseToken`, `NeedsGatewayLookup`).
  2. `IPaymentExecutionRepository` (interface: `ClaimAttemptAsync`, `FinalizeAttemptAsync`).
  3. `SqlPaymentExecutionRepository` (class: `ClaimAttemptAsync` executes an **atomic conditional PostgreSQL `UPDATE`** setting `Status = Processing`, `LeaseToken`, `LeaseExpiresAtUtc`, and incrementing `RetryCount` only when `Status IN (Pending, NeedsCheck)` or `(Status == Processing AND LeaseExpiresAtUtc <= @now)`; `FinalizeAttemptAsync` atomically checks `LeaseToken == expectedLeaseToken` before updating state).
- **Verify:** PostgreSQL Testcontainers concurrency test fires 2 parallel `ClaimAttemptAsync` calls for the same attempt and proves **strictly 1 succeeds** while the second receives `null`; stale `LeaseToken` in `FinalizeAttemptAsync` updates 0 rows.

### Task 3.9 — Execute Payment Service (Orchestrator)
- **Builds on:** Task 3.7, Task 3.8.
- **Teaching focus:** Lookup-before-charge recovery (checking `CheckStatusAsync` when recovering an expired lease or `NeedsCheck` attempt so we never double-charge).
- **Production types (1):**
  1. `ExecutePaymentService` (class: 1. `ClaimAttemptAsync` in short tx -> 2. call `IPaymentGateway` **outside** any SQL tx, running `CheckStatusAsync` first when `NeedsGatewayLookup == true` -> 3. `FinalizeAttemptAsync` in short tx mapping `Approved -> Succeeded`, `Declined/Conflict -> Failed`, `Ambiguous/RetryableFailure -> NeedsCheck` while leaving `Payment` in `Processing`).
- **Verify:** Unit tests (with a test stub `IPaymentGateway`) cover fresh charge, `NeedsGatewayLookup` recovery path, `Ambiguous` -> `NeedsCheck`, and stale-lease protection.

### Task 3.10 — RabbitMQ Payment Execution Consumer
- **Builds on:** Task 3.4, Task 3.9.
- **Teaching focus:** Manual ACK strictly after durable SQL commit, `BasicQos(0, 1, false)` channel safety, startup reconnect loops, and delayed backoff before DLQ.
- **Production types (1):**
  1. `PaymentExecutionJob` (class: `BackgroundService` consuming `payments.execute` with a bounded startup/reconnect retry loop, `BasicQos(0, 1, false)`, null-safe deserialization sending null/malformed payloads straight to DLQ without crashing, invoking `ExecutePaymentService`, `BasicAckAsync` **only after** `FinalizeAttemptAsync` commits, delayed backoff retries up to `MaxRetries`, and `BasicNack(requeue: false)` to DLQ on poison/exhausted failures).
- **Verify:** Integration test against shared RabbitMQ proves transient DB failure triggers delayed retry -> DLQ after `MaxRetries`, malformed JSON goes straight to DLQ, and successful commit ACKs once.

### Task 3.11 — Gateway Operation Store (Durable Independent State)
- **Builds on:** Task 3.7, Task 3.9.
- **Teaching focus:** Independent external durability (why the simulator's operation log must never share PayCore's Core SQL transaction).
- **Production types (3):**
  1. `GatewayOperationRecord` (record: `ExternalReference`, `Fingerprint`, `PaymentToken`, `Outcome`, `SideEffectCount`, `UpdatedAtUtc`).
  2. `IGatewayOperationStore` (interface: `FindAsync`, `SaveAsync`).
  3. `JsonGatewayOperationStore` (class: in-memory `Dictionary` hydrated once under `SemaphoreSlim` + atomic temp-file flush so reads are fast and state survives restarts).
- **Verify:** Unit tests prove persisted operations survive creating a brand-new `JsonGatewayOperationStore` instance pointing to the same file.

### Task 3.12 — Fake Payment Gateway (Stateful Simulator)
- **Builds on:** Task 3.10, Task 3.11 (now that `ExecutePaymentService` and `PaymentExecutionJob` exist to call it!).
- **Teaching focus:** Simulating `timeout_after` ambiguity (the external side effect succeeded before the network dropped) and idempotent `CheckStatusAsync` recovery.
- **Production types (1):**
  1. `FakePaymentGateway` (class: implements `IPaymentGateway` using `SandboxPaymentTokens` from Task 2.1: handles `Approved`, `Decline`, `TransientBefore`, `TimeoutBefore`, `TimeoutAfter` -> persists `Approved` side effect before returning `Ambiguous`, and `CheckStatusAsync` by `ExternalReference`; rejects same `ExternalReference` with different parameters as `Conflict`).
- **Update:** Register `JsonGatewayOperationStore` and `FakePaymentGateway` in `PayCore.Worker/Program.cs`.
- **Verify:** Tests prove `TimeoutAfter` persists `SideEffectCount == 1` before returning `Ambiguous`, `CheckStatusAsync` recovers `Approved` with `SideEffectCount == 1`, and conflicting requests for an existing reference return `Conflict`.

### Task 3.13 — Ledger Enums & Entry Model
- **Builds on:** Task 2.1.
- **Teaching focus:** Double-entry accounting fundamentals (`Debit` vs `Credit` and integer minor-unit entries per currency).
- **Production types (3):**
  1. `LedgerAccount` (enum: `GatewayClearing`, `MerchantPayable`).
  2. `LedgerDirection` (enum: `Debit`, `Credit`).
  3. `LedgerEntry` (class: `Id`, `JournalId`, `Account`, `Direction`, `AmountMinor`, `Currency`).
- **Verify:** Unit tests enforce positive amounts and currency validation on `LedgerEntry`.

### Task 3.14 — Ledger Journal, PostgreSQL Schema & Capture Posting
- **Builds on:** Task 3.8, Task 3.13.
- **Teaching focus:** Balanced append-only journals committed atomically with `Payment = Succeeded`, using a filtered unique index (`WHERE JournalType = 'Capture'`) so F4 Refunds can add reversal journals later.
- **Production types (3):**
  1. `JournalType` (enum: `Capture`, `RefundReversal`).
  2. `LedgerJournal` (class: `Id`, `PaymentId`, `PaymentAttemptId`, `MerchantId`, `Type`, `AmountMinor`, `Currency`, `PostedAtUtc`, `Entries`; factory `CreateCapture(...)` producing balanced Debit `GatewayClearing` + Credit `MerchantPayable`).
  3. `LedgerJournalConfiguration` (class: maps `LedgerJournals` + owned/child `LedgerEntries`, filtered unique index on `PaymentId` `WHERE JournalType = 'Capture'`, filtered unique index on `PaymentAttemptId` `WHERE PaymentAttemptId IS NOT NULL`).
- **Update:** Add migration `AddLedger` and update `SqlPaymentExecutionRepository.FinalizeAttemptAsync` to create `LedgerJournal.CreateCapture(...)` **inside the same PostgreSQL transaction** as `Payment = Succeeded` (and never on `Failed` or `NeedsCheck`).
- **Verify:** PostgreSQL integration tests prove `Succeeded` creates 1 balanced journal, `Failed`/`NeedsCheck` create 0 journals, and inserting a second `Capture` journal for the same `PaymentId` fails at the PostgreSQL unique constraint.

### Task 3.15 — Payment Reconciliation Repository (With Terminal Exhaustion)
- **Builds on:** Task 3.1, Task 3.14.
- **Teaching focus:** Bounded automatic reconciliation (covering `NeedsCheck`, expired `Processing` leases, **AND stale `Pending` attempts whose message was lost/DLQ'd**), plus transitioning exhausted attempts to terminal `Failed ("RecoveryExhausted")`.
- **Production types (3):**
  1. `ReconciliationPolicy` (static class: `MaxAutomaticAttempts = 5`, `StalePendingAge = 2 minutes`).
  2. `IReconciliationRepository` (interface: `GetRecoverableAttemptsAsync`, `FailExhaustedAttemptsAsync`).
  3. `SqlReconciliationRepository` (class: uses `(Status, LeaseExpiresAtUtc, RetryCount)` index to find recoverable `NeedsCheck`, expired `Processing`, and stale `Pending` attempts with `RetryCount < 5`; transitions `RetryCount >= 5` non-terminal attempts to terminal `Failed` with reason `"RecoveryExhausted"` and sets `Payment` to `Failed` with 0 ledger entries).
- **Verify:** PostgreSQL integration tests prove: (a) stale `Pending` attempts older than threshold are picked up, and (b) attempts reaching `RetryCount == 5` transition to terminal `Failed ("RecoveryExhausted")` with `Payment = Failed` and 0 ledger journals.

### Task 3.16 — Reconciliation Job & Full Container E2E Tests
- **Builds on:** Task 3.6, Task 3.10, Task 3.12, Task 3.15.
- **Teaching focus:** Verifying an entire async payment pipeline end-to-end across real PostgreSQL and RabbitMQ containers.
- **Production types (1):**
  1. `ReconciliationJob` (class: `BackgroundService` every 30s calling `FailExhaustedAttemptsAsync` then republishing recoverable `PaymentExecutionRequested` messages via `IExecutionMessagePublisher`).
- **Verify:** Real **PostgreSQL + RabbitMQ Testcontainers** E2E tests prove:
  1. `POST /v1/payments` (`tok_sandbox_approved`) -> `Outbox` -> `RabbitMQ` -> `PaymentExecutionJob` -> `FakePaymentGateway` -> `Succeeded` + 1 balanced `LedgerJournal`.
  2. `tok_sandbox_timeout_after` -> `NeedsCheck` -> `ReconciliationJob` -> `CheckStatusAsync` -> `Succeeded` + 1 `LedgerJournal` (`SideEffectCount == 1`).
  3. Exhausted attempts (`RetryCount == 5`) -> terminal `Failed ("RecoveryExhausted")` with `Payment = Failed`.
  4. Stale `Pending` attempt -> swept by `ReconciliationJob` -> recovered to `Succeeded`.

---

## Feature 4 — Refunds

### Task 4.1 — Refund Domain & Idempotency
- **Builds on:** Task 2.3, Task 3.14.
- **Teaching focus:** Keeping `Refund` lifecycle separate from `Payment.Status` so partial/failed/ambiguous refunds never corrupt capture state.
- **Production types (3):**
  1. `RefundStatus` (enum: `Pending`, `Processing`, `NeedsCheck`, `Succeeded`, `Failed`).
  2. `Refund` (class: `Id`, `PaymentId`, `MerchantId`, `Amount`, `SandboxToken`, `ExternalReference = $"refund-{id:N}"`, `Status`, `RetryCount`, `LeaseToken`, `LeaseExpiresAtUtc`, `FailureReason`).
  3. `RefundIdempotencyRecord` (class: `Id`, `MerchantId`, `KeyHash`, `RequestHash`, `RefundId`, `CreatedAtUtc`).
- **Verify:** Unit tests enforce positive amounts, `ExternalReference` prefix `"refund-"`, and guarded state transitions.

### Task 4.2 — Refund PostgreSQL Schema & Ledger Reversal Support
- **Builds on:** Task 3.14, Task 4.1.
- **Teaching focus:** Extending `LedgerJournal` with filtered unique indexes so one `Payment` can have 1 `Capture` journal plus multiple `RefundReversal` journals.
- **Production types (3):**
  1. `RefundExecutionRequested` (record: `RefundId`, `PaymentId`, `MerchantId`, `ExternalReference`, `AmountMinor`, `Currency`, `SandboxToken`).
  2. `RefundConfiguration` (class: FK to `Payment`, index `(PaymentId, Status)`, unique `ExternalReference`).
  3. `RefundIdempotencyConfiguration` (class: unique `(MerchantId, KeyHash)`).
- **Update:** Add nullable `RefundId` + `CreateRefundReversal(...)` factory (Debit `MerchantPayable`, Credit `GatewayClearing`) to `LedgerJournal`, add filtered unique index `WHERE RefundId IS NOT NULL` to `LedgerJournalConfiguration`, and generate migration `AddRefunds`.
- **Verify:** PostgreSQL integration test runs `MigrateAsync()` and proves 1 `Capture` + 2 `RefundReversal` journals for the same `PaymentId` succeed, while a duplicate reversal for the same `RefundId` is blocked.

### Task 4.3 — Refund Reservation Repository (PostgreSQL Row Lock)
- **Builds on:** Task 4.2.
- **Teaching focus:** Pessimistic row locking with PostgreSQL `SELECT ... FOR UPDATE` and a transaction-scoped `SET LOCAL lock_timeout` to prevent over-refunds under parallel requests without leaking settings through pooled connections.
- **Production types (3):**
  1. `RefundRequestOutcome` (enum: `Reserved`, `Replayed`, `Conflict`, `DuplicateKey`, `PaymentNotFound`, `PaymentNotRefundable`, `CurrencyMismatch`, `ExceedsAvailableAmount`, `LockTimeout`).
  2. `IRefundReservationRepository` (interface).
  3. `SqlRefundReservationRepository` (class: short PostgreSQL transaction using `SET LOCAL lock_timeout = '2s'`; locks `Payment` with `SELECT ... FOR UPDATE` via `FromSqlInterpolated` inside that transaction; checks `Payment.Status == Succeeded` and matching `Currency`; computes `available = Captured - Succeeded - Pending/Processing/NeedsCheck`; inserts `Refund` + `RefundIdempotencyRecord` + `OutboxMessage("ExecuteRefund", "refunds.execute", ...)` atomically and handles unique violations by PostgreSQL SQLSTATE).
- **Verify:** Shared PostgreSQL Testcontainers concurrency test fires **5 parallel full-refund requests** on the same `Payment` and proves **strictly 1 succeeds** while 4 fail with `ExceedsAvailableAmount`.

### Task 4.4 — Create Refund Application Service
- **Builds on:** Task 4.3.
- **Teaching focus:** Scoped refund idempotency (same key across two refunds replays or conflicts without colliding with `CreatePayment` keys).
- **Production types (3):**
  1. `CreateRefundCommand` (record: `MerchantId`, `PaymentId`, `Amount`, `IdempotencyKey`, `SandboxToken`).
  2. `CreateRefundResult` (record: `RefundRequestOutcome Outcome`, `Refund? Refund`).
  3. `CreateRefundService` (class: hashes key & canonical refund payload, checks `RefundIdempotencyRecord`, delegates reservation, recovers `DuplicateKey` races cleanly).
- **Verify:** Unit tests cover valid partial/full refund reservation, replay, conflict, currency mismatch, and race recovery.

### Task 4.5 — Get Refunds Service & HTTP Contracts
- **Builds on:** Task 4.3, Task 4.4.
- **Teaching focus:** Merchant-scoped read models and refund summary computation (`NotRefunded`, `PartiallyRefunded`, `FullyRefunded`) without mutating `Payment.Status`.
- **Production types (3):**
  1. `GetRefundsService` (class: merchant-scoped `GetByIdAsync` & `ListByPaymentAsync` using `.AsNoTracking()`).
  2. `CreateRefundHttpRequest` (record).
  3. `RefundHttpResponse` (record).
- **Verify:** Unit tests cover merchant scoping and refund summary calculation.

### Task 4.6 — Refunds HTTP Controller
- **Builds on:** Task 1.6, Task 2.8, Task 4.4, Task 4.5.
- **Teaching focus:** Exposing async refund endpoints (`202` / `200 Replayed` / `409` / `400` / `404`) with full tenant isolation.
- **Production types (2):**
  1. `RefundListHttpResponse` (record).
  2. `RefundsController` (class: `[Authorize]`, `POST /v1/payments/{paymentId}/refunds`, `GET /v1/payments/{paymentId}/refunds`).
- **Verify:** `WebApplicationFactory` tests prove `POST` -> `GET`, replay, conflict, over-refund `400`/`409`, and `404` when Merchant B targets Merchant A's `PaymentId`.

### Task 4.7 — Refund Execution Repository & Gateway Refund Contract
- **Builds on:** Task 3.7, Task 4.2, Task 4.3.
- **Teaching focus:** Extending `IPaymentGateway` with explicit refund & refund-lookup methods and implementing race-safe refund claim/finalization with reversal ledger posting.
- **Production types (3 new + 1 interface update):**
  - Extend `IPaymentGateway` with `RefundAsync(externalRef, amountMinor, currency, sandboxToken, ct)` and `CheckRefundStatusAsync(externalRef, ct)`.
  1. `ClaimedRefundExecution` (record).
  2. `IRefundExecutionRepository` (interface: `ClaimRefundAsync`, `FinalizeRefundAsync`).
  3. `SqlRefundExecutionRepository` (class: atomic conditional `ClaimRefundAsync`; `FinalizeRefundAsync` verifying `LeaseToken` -> on `Approved` sets `Succeeded` + posts `LedgerJournal.CreateRefundReversal` in 1 SQL tx; on `Declined`/`Conflict` sets `Failed` releasing reservation; on `Ambiguous`/`RetryableFailure` sets `NeedsCheck` holding reservation).
- **Verify:** SQL tests prove concurrent `ClaimRefundAsync` has 1 winner, `Approved` posts 1 balanced reversal journal, `Declined` releases reservation, and `Ambiguous` retains reservation without posting a journal.

### Task 4.8 — Execute Refund Service & Dedicated RabbitMQ Consumer
- **Builds on:** Task 3.3, Task 3.4, Task 4.7.
- **Teaching focus:** Dedicated RabbitMQ queue routing (`refunds.execute` + `refunds.dlq`) so `ExecuteRefund` events never hit `PaymentExecutionJob`'s dead-letter guard.
- **Production types (2):**
  1. `ExecuteRefundService` (class: `ClaimRefundAsync` -> call `IPaymentGateway.RefundAsync` or `CheckRefundStatusAsync` outside SQL tx -> `FinalizeRefundAsync`).
  2. `RefundExecutionJob` (class: `BackgroundService` consuming `refunds.execute` with startup reconnect loop, `BasicQos(0, 1, false)`, null-safe deserialization straight to DLQ, delayed retry backoff, DLQ, and `BasicAckAsync` strictly after SQL commits).
- **Update:** Add `refunds.execute` queue and `refunds.dlq` declarations in `RabbitMqOptions` & `RabbitMqTopology`.
- **Verify:** RabbitMQ integration tests prove `Outbox` routes `ExecuteRefund` to `refunds.execute` while `ExecutePayment` continues routing to `payments.execute`.

### Task 4.9 — Fake Payment Gateway Refund Simulation
- **Builds on:** Task 3.12, Task 4.7, Task 4.8 (now that `ExecuteRefundService` and `RefundExecutionJob` exist to call it!).
- **Teaching focus:** Keyspace isolation in the simulator (`refund-{refundId}` vs `pay-{paymentId}`) and testing ambiguous refund timeouts.
- **Production types (0 new types):**
  - Update `FakePaymentGateway` to implement `RefundAsync` and `CheckRefundStatusAsync` backed by `IGatewayOperationStore`, handling `Approved`, `Decline`, `TransientBefore`, `TimeoutBefore`, and `TimeoutAfter` (`Ambiguous` after persisting refund side effect), plus conflict detection.
- **Verify:** Tests prove `TimeoutAfter` on a refund persists 1 side effect, returns `Ambiguous`, and `CheckRefundStatusAsync` recovers `Approved` with `SideEffectCount == 1`.

### Task 4.10 — Refund Reconciliation & Full Refund Container E2E
- **Builds on:** Task 3.15, Task 4.8, Task 4.9.
- **Teaching focus:** Preventing permanent reservation locks (transitioning exhausted ambiguous/stale refunds to terminal `Failed ("RecoveryExhausted")` so the payment's refundable balance is safely released).
- **Production types (3):**
  1. `IRefundReconciliationRepository` (interface).
  2. `SqlRefundReconciliationRepository` (class: sweeps `NeedsCheck`, expired `Processing` leases, and stale `Pending` refunds with `RetryCount < 5`; transitions `RetryCount >= 5` to terminal `Failed ("RecoveryExhausted")` releasing the reservation with 0 reversal journals).
  3. `RefundReconciliationJob` (class: `BackgroundService` every 30s finalizing exhausted refunds and republishing recoverable ones).
- **Verify:** Real PostgreSQL + RabbitMQ Testcontainers E2E tests prove: partial refund, full refund, declined refund releasing limit, `timeout_after` holding reservation until `CheckRefundStatusAsync` succeeds -> reversal journal posted, and exhausted refund (`RetryCount == 5`) -> `Failed ("RecoveryExhausted")` releasing the reservation!

---

## Feature 5 — Portfolio Demo & MVP Hardening

### Task 5.1 — Rate Limiting & Ledger Inspection Endpoint
- **Builds on:** Task 4.10.
- **Teaching focus:** Per-tenant rate limiting (`429 Too Many Requests` + `Retry-After`) and verifiable double-entry auditability via HTTP.
- **Production types (3):**
  1. `LedgerEntryHttpResponse` (record).
  2. `GetPaymentLedgerService` (class: merchant-scoped read query with `.AsNoTracking()`).
  3. `LedgerController` (class: `[Authorize]`, `GET /v1/payments/{paymentId}/ledger`, returning `404` for other tenants).
- **Update:** Configure built-in ASP.NET Core `AddRateLimiter` per authenticated `MerchantId` (plus IP fallback on unauthenticated routes).
- **Verify:** `WebApplicationFactory` tests prove balanced capture + reversal entries are returned for the owner, `404` for another merchant, and `429` + `Retry-After` when rate limit is exceeded.

### Task 5.2 — Local Docker Compose, CI & Demo Walkthrough Pack
- **Builds on:** Task 5.1.
- **Teaching focus:** Reproducible local execution and honest documentation of sandbox limits.
- **Production types (0):**
  - `docker-compose.yml` (PostgreSQL + RabbitMQ with healthchecks, non-committed dev password docs).
  - `PayCore.http` (step-by-step executable walkthrough: register merchant -> payment approved -> payment `timeout_after` recovery -> partial refund -> inspect ledger).
  - GitHub Actions CI workflow (restore, format check, build, unit/API/architecture tests, container integration tests).
  - Honest `README.md` documenting sandbox assumptions and limitations.
- **Verify:** Clean clone + `docker compose up -d` + `dotnet test` passes 100% end-to-end.
