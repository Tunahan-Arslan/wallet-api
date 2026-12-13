using Microsoft.AspNetCore.Mvc;
using WalletApi.Common;
using WalletApi.Domain;

namespace WalletApi.Features.Wallets;

/// <summary>What all endpoints that move money check and answer alike.</summary>
public static class MoneyEndpoints
{
    public static void ValidateMoneyRequest(
        this ControllerBase controller, string? idempotencyKey, long amountMinor)
    {
        if (!IdempotencyKey.IsValid(idempotencyKey))
        {
            controller.ModelState.AddModelError(
                IdempotencyKey.HeaderName,
                $"Required: 1 to {IdempotencyKey.MaxLength} letters, digits, '-' or '_'.");
        }

        if (!AmountRules.IsValid(amountMinor))
        {
            controller.ModelState.AddModelError(
                "AmountMinor", $"Must be between 1 and {AmountRules.MaxPerOperation}.");
        }
    }

    public static IActionResult ToActionResult(this ControllerBase controller, OperationResult result)
    {
        IActionResult Refused(string title) =>
            controller.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: title);

        return result.Error switch
        {
            OperationError.None => controller.StatusCode(StatusCodes.Status201Created, result.Response),
            OperationError.WalletNotFound => controller.Problem(statusCode: StatusCodes.Status404NotFound),
            OperationError.RecipientNotFound => controller.Problem(
                statusCode: StatusCodes.Status404NotFound, title: "Recipient wallet not found."),
            OperationError.TransferToOwnWallet => Refused("You cannot transfer to your own wallet."),
            OperationError.InsufficientFunds => Refused("Insufficient funds."),
            OperationError.DailyLimitExceeded => Refused("Daily transfer limit exceeded."),
            OperationError.KeyUsedForAnotherRequest =>
                Refused("This Idempotency-Key was already used for a different request."),
            _ => throw new InvalidOperationException($"Unknown operation error: {result.Error}"),
        };
    }
}
