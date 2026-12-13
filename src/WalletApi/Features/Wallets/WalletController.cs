using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WalletApi.Common;
using WalletApi.Data;
using WalletApi.Domain;

namespace WalletApi.Features.Wallets;

public sealed record WalletResponse(Guid WalletId, long BalanceMinor, string Currency);

[ApiController]
[Route("api/wallet")]
public sealed class WalletController(AppDbContext db) : ControllerBase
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
}
