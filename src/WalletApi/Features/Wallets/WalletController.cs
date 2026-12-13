using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WalletApi.Common;
using WalletApi.Data;
using WalletApi.Domain;

namespace WalletApi.Features.Wallets;

[ApiController]
[Route("api/wallet")]
public sealed class WalletController(AppDbContext db, WalletOperations operations, TransactionHistory history)
    : ControllerBase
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

    [HttpGet("transactions")]
    [ProducesResponseType<HistoryPage>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Transactions(
        [FromQuery] string? limit, [FromQuery] string? cursor, CancellationToken cancellationToken)
    {
        // An empty value binds to null, so presence is asked of the query string itself: "?limit=" is
        // an invalid value, not a missing one.
        var pageSize = TransactionHistory.DefaultPageSize;
        if (Request.Query.ContainsKey(nameof(limit))
            && !(int.TryParse(limit, NumberStyles.None, CultureInfo.InvariantCulture, out pageSize)
                && pageSize is >= 1 and <= TransactionHistory.MaxPageSize
                && Request.Query[nameof(limit)].Count == 1))
        {
            ModelState.AddModelError(
                nameof(limit), $"Must be a whole number from 1 to {TransactionHistory.MaxPageSize}.");
            return ValidationProblem(ModelState);
        }

        var userId = User.GetUserId();
        var walletId = await db.Wallets
            .Where(wallet => wallet.UserId == userId)
            .Select(wallet => (long?)wallet.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (walletId is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound);
        }

        var hasCursor = Request.Query.ContainsKey(nameof(cursor));
        var page = hasCursor && (cursor is null || Request.Query[nameof(cursor)].Count != 1)
            ? null
            : await history.ReadAsync(walletId.Value, pageSize, cursor, cancellationToken);
        if (page is null)
        {
            ModelState.AddModelError(nameof(cursor), "Not a valid cursor.");
            return ValidationProblem(ModelState);
        }

        return Ok(page);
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
        this.ValidateMoneyRequest(idempotencyKey, request.AmountMinor);
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var result = await operations.ExecuteAsync(
            User.GetUserId(), type, request.AmountMinor, idempotencyKey!, cancellationToken);

        return this.ToActionResult(result);
    }
}
