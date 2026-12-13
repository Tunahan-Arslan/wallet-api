using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using WalletApi.Data;
using WalletApi.Domain;

namespace WalletApi.Features.Wallets;

public enum OperationError
{
    None,
    WalletNotFound,
    RecipientNotFound,
    TransferToOwnWallet,
    InsufficientFunds,
    DailyLimitExceeded,
    KeyUsedForAnotherRequest,
}

public sealed record OperationResult(TransactionResponse? Response, OperationError Error)
{
    public static OperationResult Success(Transaction transaction, LedgerEntry callerEntry) => new(
        new TransactionResponse(
            transaction.PublicId, transaction.Type.ToString(), transaction.Amount, callerEntry.BalanceAfter,
            transaction.CreatedAtUtc),
        OperationError.None);

    public static OperationResult Failure(OperationError error) => new(null, error);
}

/// <summary>What a money movement did: the caller's own ledger entry, or why nothing happened.</summary>
public sealed record Movement(LedgerEntry? CallerEntry, OperationError Error)
{
    public static Movement Done(LedgerEntry callerEntry) => new(callerEntry, OperationError.None);

    public static Movement Refused(OperationError error) => new(null, error);
}

/// <summary>Runs every money operation the same way: once per idempotency key, all or nothing.</summary>
public sealed class IdempotentTransactions(AppDbContext db)
{
    /// <param name="transaction">The new, not yet saved, transaction.</param>
    /// <param name="move">
    /// Locks the wallets, changes balances and adds the ledger entries to the context.
    /// </param>
    public async Task<OperationResult> ExecuteAsync(
        Transaction transaction, Func<CancellationToken, Task<Movement>> move,
        CancellationToken cancellationToken)
    {
        // Everything below is one database transaction: any early return or exception rolls it all back.
        await using var databaseTransaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Claim the key first. A parallel request with the same key waits here on the unique index until
        // this one ends, before it has locked anything else.
        db.Transactions.Add(transaction);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            await databaseTransaction.RollbackAsync(cancellationToken);
            return await ReplayAsync(transaction, cancellationToken);
        }

        var movement = await move(cancellationToken);
        if (movement.CallerEntry is null)
        {
            return OperationResult.Failure(movement.Error);
        }

        await db.SaveChangesAsync(cancellationToken);
        await databaseTransaction.CommitAsync(cancellationToken);

        return OperationResult.Success(transaction, movement.CallerEntry);
    }

    /// <summary>The key was used before: give the original result again, moving no money.</summary>
    private async Task<OperationResult> ReplayAsync(Transaction repeated, CancellationToken cancellationToken)
    {
        // A transfer has two entries; the answer is built from the caller's one.
        var entry = await db.LedgerEntries
            .AsNoTracking()
            .Include(entry => entry.Transaction)
            .SingleAsync(
                entry => entry.Transaction.InitiatorUserId == repeated.InitiatorUserId
                    && entry.Transaction.IdempotencyKey == repeated.IdempotencyKey
                    && db.Wallets.Any(
                        wallet => wallet.Id == entry.WalletId && wallet.UserId == repeated.InitiatorUserId),
                cancellationToken);

        return entry.Transaction.RequestHash.AsSpan().SequenceEqual(repeated.RequestHash)
            ? OperationResult.Success(entry.Transaction, entry)
            : OperationResult.Failure(OperationError.KeyUsedForAnotherRequest);
    }
}
