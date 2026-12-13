# Progress

## Stage 0: planning (2026-12-13), waiting for approval

Done:
- Checked the repository: one initial commit (`.gitignore`, MIT `LICENSE`), branch `main`, no code yet.
- Checked the tools: .NET SDK 10.0.401 (runtime 10.0.12); global `dotnet-ef` 10.0.15.
- Checked SQL Server: instance `.` answers with Windows authentication, 2022 Developer (16.0.1230.4).
- Read the layout of `appointment-system` for reference.
- Wrote `CLAUDE.md`, `plan.md`, `decisions.md`, `progress.md`.

Not done: no code, no packages, no tests. Permission to create databases on `.` is not verified yet.

Next: after approval, stage 1 (skeleton and CI).

## Packages to approve for stage 1 and 2

Same versions as `appointment-system`:

| Package | Version | Used in |
|---|---|---|
| `Microsoft.EntityFrameworkCore.SqlServer` | 10.0.15 | API |
| `Microsoft.EntityFrameworkCore.Design` | 10.0.15 | API (migrations) |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | 10.0.12 | API |
| `Microsoft.AspNetCore.OpenApi` | 10.0.12 | API |
| `Swashbuckle.AspNetCore.SwaggerUI` | 11.0.1 | API (development UI) |
| `xunit` | 2.9.3 | tests |
| `xunit.runner.visualstudio` | 3.1.4 | tests |
| `Microsoft.NET.Test.Sdk` | 17.14.1 | tests |
| `coverlet.collector` | 6.0.4 | tests |
| `Microsoft.AspNetCore.Mvc.Testing` | 10.0.12 | integration tests |
| `dotnet-ef` (local tool) | 10.0.15 | migrations |
