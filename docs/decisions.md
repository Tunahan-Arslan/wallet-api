# Decision log

Short records of the important decisions: what was chosen, why, and what was rejected.
New decisions are appended. Status: `Proposed` (waiting for the owner) or `Accepted`.

| ID | Status | Decision | Why | Rejected |
|---|---|---|---|---|
| D-01 | Accepted | .NET 10, ASP.NET Core, EF Core, SQL Server, xUnit, GitHub Actions | Required by the owner | — |
| D-02 | Accepted | One API project with feature folders and a framework-free `Domain/` | Small scope, easy to read | Several Clean Architecture projects: much ceremony for six features |
| D-03 | Accepted | Money as `long` minor units; API field `amountMinor` | Exact, no rounding, no decimal places to validate | `decimal(19,2)`: also exact, friendlier JSON, but needs scale and rounding rules |
| D-04 | Accepted | Single currency (TRY) | Currency conversion is a separate problem | Multi-currency wallets |
| D-05 | Accepted | Row locks (`UPDLOCK`) in ascending wallet `Id` order, plus a check constraint | Predictable under contention, simple to test | `rowversion` with retries; `SERIALIZABLE`; a single conditional `UPDATE` |
| D-06 | Accepted | Deadlock or lock timeout: `503` + `Retry-After`, no server retry | The client can retry safely with the same key | Automatic retry inside the API |
| D-07 | Accepted | Idempotency key stored on the `Transactions` row; only successful operations are stored | One table, atomic with the money movement | Separate table with cached response bodies; in-memory cache |
| D-08 | Accepted | Signed ledger entries; deposits and withdrawals have one entry, transfers two | Enough to reconcile every wallet | Full double entry with an "external" account |
| D-09 | Accepted | Recipient is addressed by the wallet's public id | Does not reveal which e-mails are registered | Transfer by e-mail address |
| D-10 | Accepted | Daily outgoing transfer limit (50,000 TRY per UTC day) | A real business rule that must hold under concurrency | No limit |
| D-11 | Accepted | Login: rate limit per IP and account lockout (5 failures, 15 minutes) | Also covers guessing from many addresses; accepted risk: someone can lock another user out for a while | IP limit only |
| D-12 | Accepted | Own `Users` table, `PasswordHasher`, JWT without refresh token | Small and clear | Full ASP.NET Core Identity |
| D-13 | Accepted | Integration tests on real SQL Server, one throw-away database per run; CI uses a container with a per-run password | Locks and constraints must be real | In-memory provider, SQLite |
| D-14 | Accepted | Upper limit per operation: 1,000,000.00 TRY (`AmountRules.MaxPerOperation`) | plan.md requires a limit but did not set its value | No limit (overflow risk on sums) |
| D-15 | Accepted | Registering an existing e-mail answers `409`; registration is rate limited | Without e-mail verification a new account cannot be faked; the limit slows down probing | Answering `201` for existing e-mails |
| D-16 | Accepted | 5 requests per minute per IP for login and for register (separate counters); access token 60 minutes; password 8 to 128 characters | plan.md names these rules without values | Longer tokens; composition rules for passwords |
| D-17 | Proposed | Deposits and withdrawals answer `201`, also when replayed, with an identical body. `Idempotency-Key` is 1 to 64 letters, digits, `-` or `_`, case sensitive | plan.md left status code and key format open | `200` for replays; any string as a key |
| D-18 | Proposed | A SQL command timeout is answered like a deadlock or lock timeout: `503` + `Retry-After` (extends D-06) | A request stuck behind a lock ends as a command timeout; retrying with the same key is safe | `500` |
