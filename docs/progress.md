# Progress

## Stage 0: planning (2026-12-13), done

Plan and decisions D-01 to D-13 approved by the owner.

## Stage 1: skeleton and CI (2026-12-13), done

Solution, health check, throw-away test databases and the CI workflow. The owner pushed it and CI passed.

## Stage 2: authentication and wallet (2026-12-13), done

Done:
- First migration `InitialCreate`: `Users` and `Wallets` with unique indexes and `Balance >= 0`.
- `POST /api/auth/register`, `POST /api/auth/login`, `GET /api/wallet`.
- JWT (HS256), login required by default, rate limit per IP, account lockout under a row lock.
- OpenAPI document and Swagger UI in Development.

Verified locally: 15 unit and 25 integration tests pass, three runs in a row. With the row lock removed, the
parallel-guess test fails (1 counted failure instead of 5). Register, login and wallet were also tried
against the running API on a temporary database, which was dropped afterwards.

Committed by the owner; the CI result for that commit has not been checked here.

Follow-up after stage 2:
- Added a direct reference to `Microsoft.Bcl.Cryptography` 10.0.16 to fix `NU1903` (CVE-2026-128145, denial of
  service, in the transitive 10.0.2). Verified: Release rebuild with 0 warnings, no vulnerable packages
  reported, 15 unit and 25 integration tests pass.
- D-15 and D-16 accepted.

## Stage 3: deposit and withdraw (2026-12-13), done

Done:
- Migration `AddTransactionsAndLedger`: `Transactions` (unique per user and idempotency key) and `LedgerEntries`.
- `POST /api/wallet/deposits` and `POST /api/wallet/withdrawals`: idempotency key claimed first, then the wallet
  row is locked, then balance and signed ledger entry are written in one database transaction.
- `503` + `Retry-After` for deadlocks, lock timeouts and command timeouts.

Verified locally: 33 unit and 51 integration tests pass, five runs in a row. With the wallet lock removed,
50 parallel withdrawals of 100 from a balance of 1000 all succeed and parallel deposits and withdrawals lose
updates (both tests fail); the lock was restored. The running API was also tried on a temporary database.

Committed by the owner. D-17 and D-18 accepted.

## Stage 4: transfer (2026-12-13), done

Done:
- `POST /api/transfers`: both wallets locked in ascending `Id` order, two ledger entries that sum to zero,
  daily limit of 50,000 TRY per UTC day checked under the sender's lock.
- Migration `AddDailyTransferTotal`.
- Idempotency handling moved to `IdempotentTransactions`, shared with deposits and withdrawals.

Verified locally: 37 unit and 71 integration tests pass, eight runs in a row. The running API was also tried on
a temporary database.

Experiments (temporary code changes, reverted afterwards):
- Sender wallet read without a lock: 40 of 40 parallel transfers succeed where 10 are allowed, both for the
  balance and for the daily limit.
- Higher `Id` locked first for everyone: tests still pass, because the order is still the same for all.
- Sender locked first (no common order): the opposite-direction tests fail with `503`; the log shows SQL Server
  deadlock errors (1205) and no command timeouts.

Committed by the owner. D-19 and D-20 accepted.

## Stage 5: history (2026-12-13), done

Done:
- `GET /api/wallet/transactions` with keyset pagination and an opaque cursor.
- Migration `CoverHistoryQuery`: the history index now covers the query.

Verified locally: 37 unit and 97 integration tests pass, five runs in a row. A test captures the SQL the
endpoint sends and checks the real execution plan: an index seek reading 21 rows for a page of 20. Before the
index change the same test showed a clustered index scan of 50,021 rows. Paging was also tried against the
running API, including a restart between two pages.

Committed by the owner. D-21, D-22 and D-23 accepted.

## Stage 6: hardening (2026-12-13), waiting for approval

Done:
- D-21: `counterpartyWalletId` in the history (migration `CoverCounterpartyLookup` keeps the lookup an index seek).
- Migration `MakeLedgerAppendOnly`: triggers reject `UPDATE` and `DELETE` on `Transactions` and `LedgerEntries`.
- Expected duplicates are no longer logged as errors (D-24).
- Malformed bodies no longer return parser messages with class names (D-25).
- A whole-system consistency check, run at the end of the concurrency tests.
- Tests for error response leaks, secrets in logs, and Swagger/OpenAPI only in Development.
- [known-limitations.md](known-limitations.md).

Security review: no vulnerable packages reported; the only password-like values in the repository are test
values in the test projects. Findings fixed: class names in `400` answers, e-mail addresses in the log on a
second registration. Finding documented, not fixed: `TRUNCATE TABLE LedgerEntries` gets past the triggers.

Verified locally: 37 unit and 125 integration tests pass, five runs in a row.

Not verified: CI has not run for this stage.

Open: D-24 and D-25 are proposed.

Next: stage 7 (portfolio finish), after the owner's approval.

## Running locally

```powershell
dotnet user-secrets set "ConnectionStrings:Default" "<connection string with a database name>" --project src/WalletApi
dotnet user-secrets set "Jwt:SigningKey" "<at least 32 random bytes>" --project src/WalletApi
dotnet tool restore
dotnet ef database update --project src/WalletApi
dotnet run --project src/WalletApi
```

Swagger UI: http://localhost:5080/swagger

Tests need `TEST_SQLSERVER` (a connection string without a database name):

```powershell
dotnet test WalletApi.slnx
```

## Packages

All packages approved for stages 1 and 2 are installed, in the versions of `appointment-system`. In addition,
`Microsoft.Bcl.Cryptography` 10.0.16 is referenced for the security fix above.
