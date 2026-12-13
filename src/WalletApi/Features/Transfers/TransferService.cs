using Microsoft.EntityFrameworkCore;
using WalletApi.Common;
using WalletApi.Data;
using WalletApi.Domain;
using WalletApi.Features.Wallets;

namespace WalletApi.Features.Transfers;

public sealed class TransferService(AppDbContext db, IdempotentTransactions transactions, TimeProvider time)
{
    public async Task<OperationResult> TransferAsync(
        long userId, Guid recipientWalletId, long amount, string idempotencyKey,
        CancellationToken cancellationToken)
    {
        // Wallet ids never change and wallets are never deleted, so finding them needs no lock.
        var senderId = await db.Wallets
            .Where(wallet => wallet.UserId == userId)
            .Select(wallet => (long?)wallet.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (senderId is null)
        {
            return OperationResult.Failure(OperationError.WalletNotFound);
        }

        var recipientId = await db.Wallets
            .Where(wallet => wallet.PublicId == recipientWalletId)
            .Select(wallet => (long?)wallet.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (recipientId is null)
        {
            return OperationResult.Failure(OperationError.RecipientNotFound);
        }

        if (recipientId == senderId)
        {
            return OperationResult.Failure(OperationError.TransferToOwnWallet);
        }

        var transaction = new Transaction(
            TransactionType.Transfer, amount, userId, idempotencyKey,
            IdempotencyKey.HashRequest(nameof(TransactionType.Transfer), amount, recipientWalletId),
            time.GetUtcNow().UtcDateTime);

        return await transactions.ExecuteAsync(
            transaction,
            token => MoveAsync(transaction, senderId.Value, recipientId.Value, amount, token),
            cancellationToken);
    }

    private async Task<Movement> MoveAsync(
        Transaction transaction, long senderId, long recipientId, long amount,
        CancellationToken cancellationToken)
    {
        // Always the lower Id first, whoever sends. Two opposite transfers then queue on the same wallet
        // instead of each holding one and waiting for the other (deadlock).
        var first = await LockAsync(Math.Min(senderId, recipientId), cancellationToken);
        var second = await LockAsync(Math.Max(senderId, recipientId), cancellationToken);
        var (sender, recipient) = first.Id == senderId ? (first, second) : (second, first);

        // The day is the one in which the money moves, so it is read after the locks are held.
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        if (!sender.TryCountOutgoingTransfer(amount, today))
        {
            return Movement.Refused(OperationError.DailyLimitExceeded);
        }

        var debit = sender.Post(transaction, -amount);
        if (debit is null)
        {
            return Movement.Refused(OperationError.InsufficientFunds);
        }

        // Adding money cannot make a balance negative, so there is always an entry.
        var credit = recipient.Post(transaction, amount)!;

        db.LedgerEntries.AddRange(debit, credit);
        return Movement.Done(debit);
    }

    private async Task<Wallet> LockAsync(long walletId, CancellationToken cancellationToken) =>
        await db.LockWalletByIdAsync(walletId, cancellationToken)
            ?? throw new InvalidOperationException($"Wallet {walletId} disappeared.");
}
