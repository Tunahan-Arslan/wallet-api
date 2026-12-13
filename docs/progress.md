# Progress

## Stage 0: planning (2026-12-13), done

Plan and decisions D-01 to D-13 approved by the owner.

## Stage 1: skeleton and CI (2026-12-13), done

Solution, health check, throw-away test databases and the CI workflow. The owner pushed it and CI passed.

## Stage 2: authentication and wallet (2026-12-13), waiting for approval

Done:
- First migration `InitialCreate`: `Users` and `Wallets` with unique indexes and `Balance >= 0`.
- `POST /api/auth/register`, `POST /api/auth/login`, `GET /api/wallet`.
- JWT (HS256), login required by default, rate limit per IP, account lockout under a row lock.
- OpenAPI document and Swagger UI in Development.

Verified locally: 15 unit and 25 integration tests pass, three runs in a row. With the row lock removed, the
parallel-guess test fails (1 counted failure instead of 5). Register, login and wallet were also tried
against the running API on a temporary database, which was dropped afterwards.

Not verified: CI has not run for this stage.

Open:
- The build reports `NU1903` for `Microsoft.Bcl.Cryptography` 10.0.2 (transitive; CVE-2026-128145, denial of
  service, published 2026-12-10, fixed in 10.0.16). Fixing it needs a direct package reference, which waits
  for the owner's approval.
- D-15 and D-16 are proposed.

Next: stage 3 (deposit and withdraw).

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

All packages approved for stages 1 and 2 are installed, in the versions of `appointment-system`.
