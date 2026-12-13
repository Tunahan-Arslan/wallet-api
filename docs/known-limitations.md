# Known limitations

What this project deliberately does not handle, or handles only for a single server. Worth reading before
running it anywhere but on a developer machine.

## Abuse protection
- **The rate limit is per IP address.** Behind a reverse proxy or load balancer every request seems to come
  from the proxy, so all users would share one limit (5 logins per minute for everybody). Forwarded headers
  would have to be configured, trusting only that proxy.
- Rate limit counters live in memory: each instance counts for itself and a restart resets them.
- Only login and registration are rate limited. Money and history endpoints are not.
- The account lockout can be used to lock another person out for 15 minutes at a time.

## Accounts and tokens
- Registering an existing e-mail answers `409`, which shows that the address has an account. There is no
  e-mail verification that would allow a neutral answer.
- No refresh tokens and no logout: a token stays valid for its 60 minutes, also if the account gets locked.

## Running more than one instance
- **Data Protection keys must be shared.** The history cursor is protected with them. With separate keys, a
  cursor from one instance is rejected (`400`) by another. The same happens if the keys are lost, for example
  in a container without persistent storage. Only open cursors are affected, no data.
- The UTC day of the daily limit comes from each instance's clock; the clocks must be synchronised.

## Ledger protection
- The triggers reject `UPDATE` and `DELETE` on `Transactions` and `LedgerEntries`. They are a guard against
  mistakes and application bugs, not against someone who administers the database:
  - a login with `ALTER` permission can disable or drop them;
  - **`TRUNCATE TABLE LedgerEntries` does not fire triggers and empties the table** (`Transactions` cannot be
    truncated, because a foreign key points to it);
  - `Wallets.Balance` itself can be changed by anyone with `UPDATE` permission.
- In a real deployment the API's database login should not have `ALTER` permission, and migrations should run
  with a different login.

## Logging
- If Entity Framework's log level is turned up to `Debug`, the message of a duplicate-key error can contain an
  e-mail address (the value that was refused). It is not written at the default level.

## Hosting
- The API does not redirect to HTTPS, send HSTS or add other security headers. The hosting setup must
  provide TLS.
- `AllowedHosts` is `*`.

## Scope
- Fake money, one currency, no fees, no reversals or refunds, no admin functions.
- Idempotency keys are kept forever.
- `createdAtUtc` is when a request arrived, while the history order and the daily limit follow when the money
  moved. Under contention or right at midnight UTC the two can differ slightly.
