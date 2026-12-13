# Progress

## Stage 0: planning (2026-12-13), done

Plan and decisions D-01 to D-13 approved by the owner.

## Stage 1: skeleton and CI (2026-12-13), waiting for approval

Done:
- Verified that the Windows login can create and drop databases on `.`.
- Solution with the API project and two test projects; local tool `dotnet-ef` 10.0.15.
- `GET /api/health` with a real database check; ProblemDetails for errors; startup fails without a connection string.
- `AmountRules` (first domain rule, limit is D-14, proposed).
- Integration test host that creates a throw-away database from `TEST_SQLSERVER` and drops it.
- CI workflow `.github/workflows/ci.yml`.

Verified locally: Release build with 0 warnings; 8 unit and 3 integration tests pass; no test database left
behind; the running API answered `200 Healthy`; without a connection string it refuses to start.

Not verified: the CI workflow has never run. It runs for the first time when the owner pushes.

Next: stage 2 (authentication and wallet).

## Running locally

```powershell
dotnet user-secrets set "ConnectionStrings:Default" "<connection string with a database name>" --project src/WalletApi
dotnet run --project src/WalletApi
```

Tests need `TEST_SQLSERVER` (a connection string without a database name):

```powershell
dotnet test WalletApi.slnx
```

## Packages approved for stages 1 and 2

Added in stage 1: `Microsoft.EntityFrameworkCore.SqlServer` 10.0.15, `xunit` 2.9.3,
`xunit.runner.visualstudio` 3.1.4, `Microsoft.NET.Test.Sdk` 17.14.1, `coverlet.collector` 6.0.4,
`Microsoft.AspNetCore.Mvc.Testing` 10.0.12, `dotnet-ef` 10.0.15 (local tool).

For stage 2: `Microsoft.EntityFrameworkCore.Design` 10.0.15,
`Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.12, `Microsoft.AspNetCore.OpenApi` 10.0.12,
`Swashbuckle.AspNetCore.SwaggerUI` 11.0.1.
