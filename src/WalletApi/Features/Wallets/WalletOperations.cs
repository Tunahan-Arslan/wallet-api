using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using WalletApi.Common;
using WalletApi.Data;
using WalletApi.Domain;

namespace WalletApi.Features.Wallets;

public enum OperationError
{
    None,
    WalletNotFound,
    InsufficientFunds,
    KeyUsedForAnotherRequest,
}

public sealed record OperationResult(TransactionResponse? Response, OperationError Error)
{
    public static OperationResult Success(Transaction transaction, LedgerEntry entry) => new(
        new TransactionResponse(
            transaction.PublicId, transaction.Type.ToString(), transaction.Amount, entry.BalanceAfter,
            transaction.CreatedAtUtc),
        OperationError.None);

    public static OperationResult Failure(OperationError error) => new(null, error);
}

public sealed class WalletOperations(AppDbContext db, TimeProvider time)
{
    public async Task<OperationResult> ExecuteAsync(
        long userId, TransactionType type, long amount, string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var requestHash = IdempotencyKey.HashRequest(type.ToString(), amount);
        var transaction = new Transaction(
            type, amount, userId, idempotencyKey, requestHash, time.GetUtcNow().UtcDateTime);

        // Everything below is one database transaction: any early return or exception rolls it all back.
        await using var databaseTransaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // 1. Claim the key. A parallel request with the same key waits here on the unique index until
        //    this one ends, before it has locked anything else.
        db.Transactions.Add(transaction);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            await databaseTransaction.RollbackAsync(cancellationToken);
            return await ReplayAsync(userId, idempotencyKey, requestHash, cancellationToken);
        }

        // 2. Lock the wallet, so that the balance checked is the balance that gets changed.
        var wallet = await db.LockWalletByUserIdAsync(userId, cancellationToken);
        if (wallet is null)
        {
            return OperationResult.Failure(OperationError.WalletNotFound);
        }

        // 3. Change the balance and write the ledger entry together.
        var entry = wallet.Post(transaction, type == TransactionType.Deposit ? amount : -amount);
        if (entry is null)
        {
            return OperationResult.Failure(OperationError.InsufficientFunds);
        }

        db.LedgerEntries.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
        await databaseTransaction.CommitAsync(cancellationToken);

        return OperationResult.Success(transaction, entry);
    }

    /// <summary>The key was used before: give the original result again, moving no money.</summary>
    private async Task<OperationResult> ReplayAsync(
        long userId, string idempotencyKey, byte[] requestHash, CancellationToken cancellationToken)
    {
        var entry = await db.LedgerEntries
            .AsNoTracking()
            .Include(entry => entry.Transaction)
            .SingleAsync(
                entry => entry.Transaction.InitiatorUserId == userId
                    && entry.Transaction.IdempotencyKey == idempotencyKey,
                cancellationToken);

        return entry.Transaction.RequestHash.AsSpan().SequenceEqual(requestHash)
            ? OperationResult.Success(entry.Transaction, entry)
            : OperationResult.Failure(OperationError.KeyUsedForAnotherRequest);
    }
}
