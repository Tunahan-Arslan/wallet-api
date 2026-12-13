using Microsoft.EntityFrameworkCore;
using WalletApi.Data;

namespace WalletApi.Features.Wallets;

/// <summary>
/// Reads one wallet's ledger, newest first, by keyset: "entries with an id below the last one seen".
/// The index on (WalletId, Id) answers that directly, however deep the page is.
/// </summary>
/// <remarks>
/// Entries of one wallet are only inserted while the wallet is locked, so their ids follow commit
/// order: an entry can never appear later below a cursor that was already handed out.
/// </remarks>
public sealed class TransactionHistory(AppDbContext db, HistoryCursor cursors)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <returns>Null when the cursor is not one handed out for this wallet.</returns>
    public async Task<HistoryPage?> ReadAsync(
        long walletId, int pageSize, string? cursor, CancellationToken cancellationToken)
    {
        var entries = db.LedgerEntries.AsNoTracking().Where(entry => entry.WalletId == walletId);
        if (cursor is not null)
        {
            if (!cursors.TryDecode(walletId, cursor, out var before))
            {
                return null;
            }

            entries = entries.Where(entry => entry.Id < before);
        }

        // One more than asked for, to know whether there is a next page.
        var rows = await entries
            .OrderByDescending(entry => entry.Id)
            .Take(pageSize + 1)
            .Select(entry => new
            {
                entry.Id,
                entry.Amount,
                entry.BalanceAfter,
                entry.Transaction.PublicId,
                entry.Transaction.Type,
                entry.Transaction.CreatedAtUtc,
                // A transfer has a second entry, in the other wallet; deposits and withdrawals have none.
                // Only that wallet's public id is read: never its owner or its balance.
                Counterparty = db.LedgerEntries
                    .Where(other => other.TransactionId == entry.TransactionId && other.WalletId != entry.WalletId)
                    .Join(db.Wallets, other => other.WalletId, wallet => wallet.Id,
                        (other, wallet) => (Guid?)wallet.PublicId)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var page = rows.Take(pageSize).ToList();
        var items = page
            .Select(row => new HistoryItem(
                row.PublicId, row.Type.ToString(), row.Amount, row.BalanceAfter, row.CreatedAtUtc, row.Counterparty))
            .ToList();
        var nextCursor = rows.Count > pageSize ? cursors.Encode(walletId, page[^1].Id) : null;

        return new HistoryPage(items, nextCursor);
    }
}
