using Microsoft.AspNetCore.Mvc;
using WalletApi.Common;
using WalletApi.Features.Wallets;

namespace WalletApi.Features.Transfers;

/// <summary>The sender is always the caller's own wallet; only the recipient is named.</summary>
public sealed record TransferRequest(Guid RecipientWalletId, long AmountMinor);

[ApiController]
[Route("api/transfers")]
public sealed class TransfersController(TransferService transfers) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<TransactionResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Create(
        TransferRequest request,
        [FromHeader(Name = IdempotencyKey.HeaderName)] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        this.ValidateMoneyRequest(idempotencyKey, request.AmountMinor);
        if (request.RecipientWalletId == Guid.Empty)
        {
            ModelState.AddModelError(nameof(request.RecipientWalletId), "Required.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var result = await transfers.TransferAsync(
            User.GetUserId(), request.RecipientWalletId, request.AmountMinor, idempotencyKey!,
            cancellationToken);

        return this.ToActionResult(result);
    }
}
