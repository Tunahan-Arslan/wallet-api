using WalletApi.Common;
using WalletApi.Data;
using WalletApi.Domain;

namespace WalletApi.Features.Wallets;

/// <summary>Deposits and withdrawals: one wallet, one ledger entry.</summary>
public sealed class WalletOperations(AppDbContext db, IdempotentTransactions transactions, TimeProvider time)
{
    public Task<OperationResult> ExecuteAsync(
        long userId, TransactionType type, long amount, string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var transaction = new Transaction(
            type, amount, userId, idempotencyKey, IdempotencyKey.HashRequest(type.ToString(), amount),
            time.GetUtcNow().UtcDateTime);

        return transactions.ExecuteAsync(
            transaction,
            async token =>
            {
                // Lock the wallet, so that the balance checked is the balance that gets changed.
                var wallet = await db.LockWalletByUserIdAsync(userId, token);
                if (wallet is null)
                {
                    return Movement.Refused(OperationError.WalletNotFound);
                }

                var entry = wallet.Post(transaction, type == TransactionType.Deposit ? amount : -amount);
                if (entry is null)
                {
                    return Movement.Refused(OperationError.InsufficientFunds);
                }

                db.LedgerEntries.Add(entry);
                return Movement.Done(entry);
            },
            cancellationToken);
    }
}
