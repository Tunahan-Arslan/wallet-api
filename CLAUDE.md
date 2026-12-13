# wallet-api

A digital wallet and money transfer REST API (fake money, no real payments). A portfolio project with
real business rules, focused on correctness, security and tests.

Stack: .NET 10, ASP.NET Core Web API, EF Core, SQL Server, xUnit, GitHub Actions.

## Working rules

- Do **one stage at a time**. When it is finished, stop and report. Continue only after the owner approves.
- Write reports to the owner in **Turkish**, in plain language.
- Code, comments, suggested commit messages, README and docs are in **English**.
- Really run the tests. Never present something that was not run as if it had worked.
- **Never commit, push or switch branches.** The owner commits. End every stage with a suggested commit message.
- No secrets in the repository: no passwords, connection strings or keys. Use user-secrets or environment
  variables. `.env.example` keeps its values empty.
- **Ask before** installing a package or making a big decision.
- Keep `docs/` up to date (`decisions.md`, `progress.md`).

## Where things are

- `docs/plan.md`: scope, architecture, safety design, test strategy, stages.
- `docs/decisions.md`: decision log. `Proposed` entries are not approved yet.
- `docs/progress.md`: what is done, what is next.

## Environment

- .NET SDK 10.0.401, SQL Server 2022 Developer on the default instance (`.`), Windows authentication. No Docker.
- The sibling folder `../appointment-system` is a structural reference only. This project must not depend on it.
