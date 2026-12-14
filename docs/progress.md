# Progress

All planned stages are done; stage 7 is waiting for approval. How to run and test the project is in the
[README](../README.md).

| Stage | Content | Status |
|---|---|---|
| 0 | Plan and decisions | Done |
| 1 | Solution, health check, throw-away test databases, CI workflow | Done, CI passed |
| 2 | Registration, login, JWT, wallet, rate limit, lockout | Done |
| 3 | Deposit and withdraw: idempotency, row lock, ledger | Done |
| 4 | Transfer: ordered locking, daily limit | Done |
| 5 | History: keyset pagination, covering index | Done |
| 6 | Hardening: append-only triggers, safer errors and logs, consistency check, known limitations | Done |
| 7 | Portfolio finish: README, `requests.http` | Waiting for approval |

## Last verification (2026-12-14, local)

- 37 unit and 125 integration tests pass.
- The README steps were followed on a fresh copy of the files (restore, build, user secrets, migrations, run),
  and the requests of `requests.http` were sent in order by a script, with the expected answers. They have not
  been run from Visual Studio or VS Code.
- The Mermaid diagrams in the README have not been rendered yet.
- No vulnerable packages reported (stage 6).
- The pictures in `docs/screenshots` were taken from Swagger UI of the locally running API. The repeated
  transfer returned the same body and the money moved once.

## Notes
- `Microsoft.Bcl.Cryptography` 10.0.16 is referenced directly to fix `NU1903` (CVE-2026-128145, denial of
  service, in the transitive 10.0.2).
- What is deliberately not handled: [known-limitations.md](known-limitations.md).
