namespace WalletApi.Features.Wallets;

public sealed record WalletResponse(Guid WalletId, long BalanceMinor, string Currency);

/// <summary>Body of a deposit or a withdrawal. A missing amount reads as 0 and is rejected.</summary>
public sealed record MoneyRequest(long AmountMinor);

/// <summary>The result of a deposit or a withdrawal. BalanceMinor is the balance right after it.</summary>
public sealed record TransactionResponse(
    Guid TransactionId, string Type, long AmountMinor, long BalanceMinor, DateTime CreatedAtUtc);
