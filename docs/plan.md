# Plan

Status: **approved** (2026-12-13). Decisions are recorded in [decisions.md](decisions.md).

## Scope

- Register and log in (JWT).
- One wallet per user, created at registration.
- Deposit and withdraw (fake money).
- Transfer between two wallets.
- Immutable ledger and transaction history.
- Balance query.

Out of scope: real payments, multiple currencies, fees, reversals, roles and admin screens, refresh tokens,
e-mail verification, web UI, Docker.

## API

| Method | Path | Auth | Notes |
|---|---|---|---|
| POST | `/api/auth/register` | no | Creates the user and the wallet in one transaction |
| POST | `/api/auth/login` | no | Rate limited |
| GET | `/api/wallet` | yes | Own wallet id and balance |
| POST | `/api/wallet/deposits` | yes | `Idempotency-Key` required |
| POST | `/api/wallet/withdrawals` | yes | `Idempotency-Key` required |
| POST | `/api/transfers` | yes | `Idempotency-Key` required |
| GET | `/api/wallet/transactions` | yes | Own history, newest first, keyset pagination |
| GET | `/api/health` | no | Includes a database check |

The source wallet always comes from the token, never from the request body.

## Architecture

One API project with feature folders. The business rules live in `Domain/`, which has no dependency on
ASP.NET Core or EF Core, so unit tests can cover them without a database.

```
src/WalletApi/
  Domain/          Money rules, Wallet, Transaction, LedgerEntry
  Features/
    Auth/          register, login, tokens, rate limit
    Wallets/       balance, deposit, withdraw, history
    Transfers/     transfer
  Data/            DbContext, configurations, migrations, row locks
  Common/          errors (ProblemDetails), current user, idempotency
  Program.cs
tests/
  WalletApi.UnitTests/
  WalletApi.IntegrationTests/
docs/
.github/workflows/ci.yml
```

Controllers call a feature service; the service uses the `DbContext` directly (no repository layer).

## Data model

| Table | Main columns | Rules enforced by the database |
|---|---|---|
| `Users` | `Id`, `Email`, `PasswordHash` | unique `Email` |
| `Wallets` | `Id`, `PublicId`, `UserId`, `Balance`, `OutgoingTransferDay`, `OutgoingTransferTotal` | unique `UserId`, unique `PublicId`, `Balance >= 0` |
| `Transactions` | `Id`, `PublicId`, `Type`, `Amount`, `InitiatorUserId`, `IdempotencyKey`, `RequestHash`, `CreatedAt` | unique (`InitiatorUserId`, `IdempotencyKey`), `Amount > 0` |
| `LedgerEntries` | `Id`, `TransactionId`, `WalletId`, `Amount` (signed), `BalanceAfter` | `Amount <> 0`, `BalanceAfter >= 0`, no update or delete |

A deposit or withdrawal writes one ledger entry. A transfer writes two that sum to zero.
`Wallets.Balance` is a stored copy for fast reads and checks; it must always equal the sum of the wallet's
ledger entries.

## Correctness and security

### Money
Integers in the smallest unit (`long` in C#, `bigint` in SQL; 1250 means 12.50 TRY). No floating point and no
rounding. Amounts must be positive whole numbers with an upper limit per operation; additions are overflow
checked.

### Atomicity
Each money operation is one database transaction: claim the idempotency key, lock, check, update balances,
insert ledger entries, commit. Any failure rolls back all of it.

### Concurrency: no negative balance
The wallet row is read with `UPDLOCK, ROWLOCK` inside the transaction, so a second operation on the same
wallet waits and then sees the new balance. The `Balance >= 0` check constraint is the last safety net.

### Deadlocks
A transfer locks its two wallets with **two separate statements, always in ascending `Id` order**, so
opposite transfers (A to B, B to A) cannot wait on each other in a cycle. If SQL Server still reports a
deadlock or lock timeout, the transaction is rolled back and the API answers `503` with `Retry-After`;
the client retries with the same key.

### Idempotency
- Deposit, withdrawal and transfer require an `Idempotency-Key` header, scoped per user.
- The `Transactions` row (with the key and a hash of the request) is inserted first, in the same database
  transaction as the money movement. A parallel duplicate blocks on the unique index until the first one ends.
- Same key and same request: the original result is returned, rebuilt from the stored rows. Nothing moves twice.
- Same key and different request: `422`.
- A failed operation (for example insufficient funds) rolls back, so it does not use up the key.

### History
Keyset pagination over the caller's ledger entries, newest first: "entries with an id below the cursor",
never `OFFSET`. The index on `LedgerEntries (WalletId, Id)` includes the other columns the query reads, so a
page costs the same however old it is. Entries of one wallet are inserted only while it is locked, so their
ids follow commit order and paging cannot skip entries. `createdAtUtc` is when the request arrived; under
contention it can differ slightly from that order.

### Business rules
| Case | Answer |
|---|---|
| Amount zero, negative, fractional or above the limit | `400` |
| Missing or malformed `Idempotency-Key` | `400` |
| Insufficient funds | `422` |
| Transfer to own wallet | `422` |
| Recipient wallet does not exist | `404` |
| Daily outgoing transfer limit exceeded | `422` |

The daily limit is checked while the sender's wallet is locked, so parallel transfers cannot pass it together.

### Ledger immutability
No update or delete path in the code, plus a database trigger that rejects `UPDATE` and `DELETE` on
`LedgerEntries` and `Transactions`. A database administrator can still get around them; see
[known-limitations.md](known-limitations.md), which the README will point to.

### Authentication and abuse
- Passwords hashed with ASP.NET Core's `PasswordHasher` (part of the shared framework).
- JWT, HS256, short lifetime; signing key from configuration, validated at startup.
- Every endpoint requires a login unless explicitly public.
- Login rate limit per IP and temporary account lockout after repeated failures.
- The same error for unknown e-mail, wrong password and locked account.
- Passwords, tokens and keys are never logged.

## Test strategy

**Unit tests** (no database): amount validation and overflow, wallet debit and credit rules, daily limit,
request hashing, lockout rules.

**Integration tests** (real SQL Server, through HTTP with `WebApplicationFactory`): no in-memory or SQLite
substitute, because locks, constraints and triggers are what is being tested. The server comes from the
`TEST_SQLSERVER` environment variable. Each run creates a uniquely named database, applies the migrations and
drops it afterwards.

Concurrency tests:
- many parallel withdrawals from one wallet: only as many succeed as the balance allows;
- many parallel transfers in opposite directions: no deadlock error, total money unchanged;
- the same `Idempotency-Key` sent in parallel: exactly one money movement;
- after every scenario: each balance equals the sum of its ledger entries.

While building them, the lock is removed once to confirm that the test fails without it.

**CI** (GitHub Actions, `ubuntu-latest`): start a SQL Server 2022 container with a password generated and
masked for that run, set `TEST_SQLSERVER`, then restore, build, unit tests, integration tests. No repository
secret is needed. Docker is used only in CI. Local tests run against a locally installed SQL Server, CI on Linux.

## Stages

Each stage ends with a green local build and test run, updated docs and a suggested commit message.

| # | Stage | Done when |
|---|---|---|
| 0 | Planning | This plan is approved |
| 1 | Skeleton and CI | Solution builds; health endpoint checks the database; one unit and one integration test pass locally; CI workflow written (first CI run happens after the owner pushes) |
| 2 | Authentication and wallet | Register, login, JWT, `GET /api/wallet`, rate limit and lockout; tests for each |
| 3 | Deposit and withdraw | Ledger, idempotency and locking; parallel withdrawal and duplicate-key tests pass |
| 4 | Transfer | Atomic transfer, ordered locks, limits; opposite-direction and money conservation tests pass |
| 5 | History | Paginated history; users see only their own entries |
| 6 | Hardening | Ledger triggers, security review, gaps in error handling and tests closed |
| 7 | Portfolio finish | README, API examples, OpenAPI page, final docs; README steps tried on a clean clone |
