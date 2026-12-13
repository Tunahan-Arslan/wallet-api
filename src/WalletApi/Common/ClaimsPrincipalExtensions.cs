using System.Globalization;
using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace WalletApi.Common;

public static class ClaimsPrincipalExtensions
{
    /// <summary>The id of the logged-in user, from the validated token.</summary>
    public static long GetUserId(this ClaimsPrincipal principal) =>
        long.Parse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub)!, CultureInfo.InvariantCulture);
}
