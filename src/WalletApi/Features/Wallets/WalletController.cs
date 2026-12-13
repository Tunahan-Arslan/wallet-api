using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WalletApi.Common;
using WalletApi.Data;
using WalletApi.Domain;

namespace WalletApi.Features.Wallets;

[ApiController]
[Route("api/wallet")]
public sealed class WalletController(AppDbContext db, WalletOperations operations) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<WalletResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        // The wallet is chosen by the token only; the client cannot ask for another one.
        var userId = User.GetUserId();
        var wallet = await db.Wallets
            .Where(wallet => wallet.UserId == userId)
            .Select(wallet => new WalletResponse(wallet.PublicId, wallet.Balance, Wallet.Currency))
            .SingleOrDefaultAsync(cancellationToken);

        return wallet is null ? Problem(statusCode: StatusCodes.Status404NotFound) : Ok(wallet);
    }

    [HttpPost("deposits")]
    [ProducesResponseType<TransactionResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> Deposit(
        MoneyRequest request,
        [FromHeader(Name = IdempotencyKey.HeaderName)] string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteAsync(TransactionType.Deposit, request, idempotencyKey, cancellationToken);

    [HttpPost("withdrawals")]
    [ProducesResponseType<TransactionResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> Withdraw(
        MoneyRequest request,
        [FromHeader(Name = IdempotencyKey.HeaderName)] string? idempotencyKey,
        CancellationToken cancellationToken) =>
        ExecuteAsync(TransactionType.Withdrawal, request, idempotencyKey, cancellationToken);

    private async Task<IActionResult> ExecuteAsync(
        TransactionType type, MoneyRequest request, string? idempotencyKey, CancellationToken cancellationToken)
    {
        if (!IdempotencyKey.IsValid(idempotencyKey))
        {
            ModelState.AddModelError(
                IdempotencyKey.HeaderName,
                $"Required: 1 to {IdempotencyKey.MaxLength} letters, digits, '-' or '_'.");
        }

        if (!AmountRules.IsValid(request.AmountMinor))
        {
            ModelState.AddModelError(
                nameof(request.AmountMinor), $"Must be between 1 and {AmountRules.MaxPerOperation}.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var result = await operations.ExecuteAsync(
            User.GetUserId(), type, request.AmountMinor, idempotencyKey!, cancellationToken);

        return result.Error switch
        {
            OperationError.None => StatusCode(StatusCodes.Status201Created, result.Response),
            OperationError.WalletNotFound => Problem(statusCode: StatusCodes.Status404NotFound),
            OperationError.InsufficientFunds => Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity, title: "Insufficient funds."),
            _ => Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "This Idempotency-Key was already used for a different request."),
        };
    }
}
