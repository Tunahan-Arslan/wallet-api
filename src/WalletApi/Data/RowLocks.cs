using Microsoft.EntityFrameworkCore;
using WalletApi.Domain;

namespace WalletApi.Data;

/// <summary>
/// Reads that lock the row until the surrounding transaction ends, so that a parallel request on the
/// same row waits and then sees the new values. Call only inside a transaction.
/// </summary>
public static class RowLocks
{
    public static Task<User?> LockUserByEmailAsync(
        this AppDbContext db, string email, CancellationToken cancellationToken) =>
        db.Users
            .FromSql($"SELECT * FROM Users WITH (UPDLOCK, ROWLOCK) WHERE Email = {email}")
            .SingleOrDefaultAsync(cancellationToken);

    public static Task<Wallet?> LockWalletByIdAsync(
        this AppDbContext db, long walletId, CancellationToken cancellationToken) =>
        db.Wallets
            .FromSql($"SELECT * FROM Wallets WITH (UPDLOCK, ROWLOCK) WHERE Id = {walletId}")
            .SingleOrDefaultAsync(cancellationToken);

    public static Task<Wallet?> LockWalletByUserIdAsync(
        this AppDbContext db, long userId, CancellationToken cancellationToken) =>
        db.Wallets
            .FromSql($"SELECT * FROM Wallets WITH (UPDLOCK, ROWLOCK) WHERE UserId = {userId}")
            .SingleOrDefaultAsync(cancellationToken);
}
