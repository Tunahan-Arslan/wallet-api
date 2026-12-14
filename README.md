# wallet-api

[![CI](https://github.com/Tunahan-Arslan/wallet-api/actions/workflows/ci.yml/badge.svg)](https://github.com/Tunahan-Arslan/wallet-api/actions/workflows/ci.yml)

A digital wallet and money transfer REST API built with ASP.NET Core (.NET 10), Entity Framework Core and
SQL Server.

> **The money is fake.** This is a learning and portfolio project. There are no real payments, no bank or card
> integration, and it is not meant to hold anyone's money.

The interesting part is not the endpoints but what has to stay true when requests arrive at the same time:
no negative balance, no money created or lost, no request carried out twice. These rules are tested against a
real SQL Server.

## Contents

- [Features](#features)
- [Screenshots](#screenshots)
- [Architecture](#architecture)
- [Running it](#running-it)
- [Example requests](#example-requests)
- [What I broke on purpose](#what-i-broke-on-purpose)
- [Tests and CI](#tests-and-ci)
- [Documentation](#documentation)

## Features

- Registration and login with JWT. One wallet per user, created at registration.
- Deposit, withdraw and transfer between wallets. Amounts are integers in the smallest unit (`amountMinor`:
  1250 means 12.50 TRY), so there is no rounding.
- **`Idempotency-Key`** on every money operation: a repeated request returns the original answer and moves
  nothing.
- **Row locks** so that parallel requests cannot overdraw a wallet, and a fixed lock order so that opposite
  transfers do not deadlock.
- A **daily outgoing transfer limit** of 50,000 TRY per UTC day, checked under the sender's lock.
- An **append-only ledger**: database triggers reject `UPDATE` and `DELETE`.
- Transaction history with keyset pagination and an encrypted, signed cursor.
- Login rate limit per IP address and temporary account lockout.
- Errors as `ProblemDetails`, without internal details. A busy database answers `503` with `Retry-After`.

## Screenshots

Swagger UI of the API running locally:

![Swagger UI listing the wallet, transfer and authentication endpoints](docs/screenshots/swagger-ui.png)

The same transfer sent twice with the same `Idempotency-Key`. The second answer has the same status and body,
down to `transactionId`, `balanceMinor` and `createdAtUtc`; only the `date` response header is newer. The money
moved once: the sender went from 100,000 to 97,500 and the recipient from 0 to 2,500. The access token is
replaced by `<token>` in the pictures. Click a picture to enlarge it.

| First request | Sent again |
|---|---|
| ![The first transfer answered 201](docs/screenshots/transfer-first.png) | ![The repeated transfer answered 201 with the same body](docs/screenshots/transfer-repeat.png) |

## Architecture

One API project with feature folders. The business rules live in `Domain/`, which knows nothing about
ASP.NET Core or EF Core.

```
src/WalletApi/
  Domain/          amount rules, user lockout, wallet, transaction, ledger entry
  Features/        Auth, Wallets (balance, deposit, withdraw, history), Transfers
  Data/            DbContext, configurations, migrations, row locks
  Common/          idempotency key, error handling, OpenAPI
tests/
  WalletApi.UnitTests/
  WalletApi.IntegrationTests/
```

### How a transfer runs

```mermaid
sequenceDiagram
    participant C as Client
    participant A as API
    participant DB as SQL Server
    C->>A: POST /api/transfers with token and Idempotency-Key
    A->>A: Validate token, key and amount
    A->>DB: Find sender and recipient wallet
    A->>DB: BEGIN TRANSACTION
    A->>DB: Insert the transaction row, which claims the key
    alt Key already used
        A->>DB: ROLLBACK and read the original result
        A-->>C: 201 with the original answer, or 422 if the request differs
    else New key
        A->>DB: Lock both wallets with UPDLOCK, lower Id first
        A->>A: Check the daily limit and the funds
        alt Refused
            A->>DB: ROLLBACK
            A-->>C: 422
        else Allowed
            A->>DB: Update both balances and insert two ledger entries
            A->>DB: COMMIT
            A-->>C: 201
        end
    end
```

The key is claimed **before** any wallet is locked: a parallel copy of the same request waits on the unique
index while holding nothing. A refused request is rolled back completely, so it does not use up its key.

Deposits and withdrawals follow the same steps with one wallet and one ledger entry.

### Data model

```mermaid
erDiagram
    Users ||--|| Wallets : owns
    Users ||--o{ Transactions : starts
    Transactions ||--|{ LedgerEntries : "has one or two"
    Wallets ||--o{ LedgerEntries : records

    Users {
        bigint Id PK
        nvarchar Email UK
        nvarchar PasswordHash
        int FailedLoginCount
        datetime2 LockoutEndsAtUtc
    }
    Wallets {
        bigint Id PK
        uniqueidentifier PublicId UK
        bigint UserId FK
        bigint Balance "never negative"
        date OutgoingTransferDay
        bigint OutgoingTransferTotal
    }
    Transactions {
        bigint Id PK
        uniqueidentifier PublicId UK
        nvarchar Type
        bigint Amount "always positive"
        bigint InitiatorUserId FK
        varchar IdempotencyKey "unique per user"
        binary RequestHash
        datetime2 CreatedAtUtc
    }
    LedgerEntries {
        bigint Id PK
        bigint TransactionId FK
        bigint WalletId FK
        bigint Amount "signed"
        bigint BalanceAfter
    }
```

`Wallets.Balance` is a stored copy for fast reads and checks. It must always equal the sum of the wallet's
ledger entries, and the tests check that.

The history query is covered by an index on `LedgerEntries (WalletId, Id)`. It did not start that way: without
the included columns SQL Server ignored the index and read 50,021 rows to return a page of 20 for a wallet
without recent activity. With them it reads 21. A test checks the real execution plan.

## Running it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and **SQL Server 2022 or later** (the free
Developer or Express edition is enough). The commands below are run from the repository root.

```bash
git clone https://github.com/Tunahan-Arslan/wallet-api.git
cd wallet-api
dotnet tool restore
dotnet build
```

**1. Connection string.** It is kept in [user secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets),
outside the repository. It needs your server, a database name of your choice (for example `WalletApi`) and how
to sign in.

```bash
dotnet user-secrets set "ConnectionStrings:Default" "<your connection string>" --project src/WalletApi
```

**2. JWT signing key**, at least 32 random bytes. In PowerShell:

```powershell
$bytes = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
dotnet user-secrets set "Jwt:SigningKey" ([Convert]::ToBase64String($bytes)) --project src/WalletApi
```

In bash:

```bash
dotnet user-secrets set "Jwt:SigningKey" "$(openssl rand -base64 48)" --project src/WalletApi
```

**3. Create the database and start the API.**

```bash
dotnet ef database update --project src/WalletApi
dotnet run --project src/WalletApi
```

Swagger UI is at <http://localhost:5080/swagger> (only in the Development environment, which `dotnet run` uses
here). Use its *Authorize* button with the token from the login request.

## Example requests

[`requests.http`](requests.http) contains all of these and can be run from Visual Studio, or from VS Code with
the REST Client extension. The ids and tokens below are shortened examples.

**Register** (creates the user and the wallet)

```http
POST /api/auth/register
{ "email": "alice@example.com", "password": "<8 to 128 characters>" }

201  { "walletId": "8c1f..." }
```

**Log in**

```http
POST /api/auth/login
{ "email": "alice@example.com", "password": "<password>" }

200  { "accessToken": "<token>", "expiresAtUtc": "2026-01-01T13:00:00Z" }
```

All requests below send `Authorization: Bearer <token>`.

**Deposit** (withdrawals look the same, on `/api/wallet/withdrawals`)

```http
POST /api/wallet/deposits
Idempotency-Key: 5f0c2a9e-...
{ "amountMinor": 100000 }

201  { "transactionId": "a41b...", "type": "Deposit", "amountMinor": 100000,
       "balanceMinor": 100000, "createdAtUtc": "2026-01-01T12:00:00Z" }
```

**Transfer** to another user's wallet id

```http
POST /api/transfers
Idempotency-Key: 9b7d1e44-...
{ "recipientWalletId": "3e90...", "amountMinor": 2500 }

201  { "transactionId": "c07a...", "type": "Transfer", "amountMinor": 2500,
       "balanceMinor": 97500, "createdAtUtc": "2026-01-01T12:00:05Z" }
```

**History**, newest first. Pass `nextCursor` back to get the next page; it is `null` on the last one.

```http
GET /api/wallet/transactions?limit=2

200  { "items": [
         { "transactionId": "c07a...", "type": "Transfer", "amountMinor": -2500,
           "balanceAfterMinor": 97500, "createdAtUtc": "2026-01-01T12:00:05Z",
           "counterpartyWalletId": "3e90..." },
         { "transactionId": "a41b...", "type": "Deposit", "amountMinor": 100000,
           "balanceAfterMinor": 100000, "createdAtUtc": "2026-01-01T12:00:00Z",
           "counterpartyWalletId": null } ],
       "nextCursor": null }
```

| Status | When |
|---|---|
| `400` | Invalid amount, page size, cursor or body; missing or malformed `Idempotency-Key` |
| `401` | Missing or invalid token; failed login |
| `404` | Recipient wallet does not exist |
| `409` | E-mail already registered |
| `422` | Insufficient funds, daily limit, transfer to yourself, key reused for a different request |
| `429` | Too many logins or registrations from one address |
| `503` | Deadlock or lock wait: retry with the same `Idempotency-Key` |

## What I broke on purpose

A concurrency test that passes proves little until it has been seen to fail. So I removed the protections, one
at a time, ran the tests, and put them back. These were temporary code changes; the numbers come from those
runs on one development machine.

### 1. Without the wallet row lock

| Scenario | Expected | Without `UPDLOCK` |
|---|---|---|
| 50 parallel withdrawals of 100 from a balance of 1,000 (minor units) | 10 succeed | **all 50 succeed** |
| Parallel deposits and withdrawals | final balance 10,800 | **10,230**, updates lost |

**Learned:** the `Balance >= 0` check constraint did not catch this. Every request computed its new balance
from the same old value, so no result was ever negative. It was simply wrong. The constraint is only a last
safety net; the protection is the lock.

### 2. Without the sender's lock in a transfer

40 parallel transfers from one wallet:

| Rule | Allowed | Without the lock |
|---|---|---|
| Daily limit of 50,000 TRY, transfers of 5,000 TRY each | 10 | **40**, so 200,000 TRY got past the limit |
| Funds for exactly 10 transfers | 10 | **40** |

**Learned:** a rule that is checked against a value read earlier is only as good as the lock on that read. The
daily total is therefore kept on the wallet row and changed under the same lock as the balance.

### 3. Changing the lock order

| Change | Result |
|---|---|
| Everyone locks the **higher** wallet `Id` first | all tests pass, **no deadlock** |
| No common order: everyone locks the **sender** first | **31 to 39 of 40** opposite transfers answered `503` |

The log showed SQL Server's deadlock error (1205) and no command timeouts.

**Learned:** reversing the order for everybody does not cause a deadlock. What causes it is having no common
order: then `A → B` holds A and waits for B, while `B → A` holds B and waits for A.

### 4. Without the lock on the user row at login

20 parallel wrong passwords should have counted up to the lockout at 5. The counter ended at **1**.

**Learned:** a security counter is a balance too. Without the lock, parallel guesses get around the lockout.

To make requests really overlap, several tests hold the wallet lock from a separate connection, wait until the
requests are queued in SQL Server, and then release it.

## Tests and CI

- **Unit tests** cover the rules in `Domain/` without a database.
- **Integration tests** call the API over HTTP and use a **real SQL Server**, not an in-memory substitute,
  because locks, unique indexes and triggers are what is being tested. Every test class creates its own
  database and drops it afterwards. The suite includes parallel withdrawals and transfers, duplicate keys,
  a forced deadlock, and a check that the whole ledger is consistent.

Point `TEST_SQLSERVER` at your server, **without** a database name, then run the tests. The login must be
allowed to create databases and to read server state (`VIEW SERVER STATE`); a local administrator login has
both.

```powershell
$env:TEST_SQLSERVER = "<server and sign-in part of a connection string>"
dotnet test WalletApi.slnx
```

In bash, set it with `export TEST_SQLSERVER="..."`.

GitHub Actions builds the solution and runs all tests against a SQL Server 2022 container. Its password is
generated for each run, so the repository needs no secret.

## Documentation

- [docs/plan.md](docs/plan.md): scope, design and test strategy
- [docs/decisions.md](docs/decisions.md): each decision, why, and what was rejected
- [docs/known-limitations.md](docs/known-limitations.md): what this project does not handle
- [docs/progress.md](docs/progress.md): status

The project was built in small, reviewed stages with an AI coding assistant; [CLAUDE.md](CLAUDE.md) holds the
working rules it followed.

## License

[MIT](LICENSE)
