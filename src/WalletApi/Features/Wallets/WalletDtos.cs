namespace WalletApi.Features.Wallets;

public sealed record WalletResponse(Guid WalletId, long BalanceMinor, string Currency);

/// <summary>Body of a deposit or a withdrawal. A missing amount reads as 0 and is rejected.</summary>
public sealed record MoneyRequest(long AmountMinor);

/// <summary>The result of a deposit or a withdrawal. BalanceMinor is the balance right after it.</summary>
public sealed record TransactionResponse(
    Guid TransactionId, string Type, long AmountMinor, long BalanceMinor, DateTime CreatedAtUtc);

/// <summary>
/// One change of the caller's balance. AmountMinor is negative when money left the wallet.
/// CounterpartyWalletId is the other side of a transfer, and null for deposits and withdrawals.
/// </summary>
public sealed record HistoryItem(
    Guid TransactionId, string Type, long AmountMinor, long BalanceAfterMinor, DateTime CreatedAtUtc,
    Guid? CounterpartyWalletId);

/// <summary>NextCursor is null on the last page.</summary>
public sealed record HistoryPage(IReadOnlyList<HistoryItem> Items, string? NextCursor);
