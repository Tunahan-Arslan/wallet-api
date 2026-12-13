using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using WalletApi.Domain;

namespace WalletApi.Features.Auth;

public sealed class TokenService(IOptions<JwtOptions> options, TimeProvider time)
{
    public static SymmetricSecurityKey KeyFor(JwtOptions options) =>
        new(Encoding.UTF8.GetBytes(options.SigningKey));

    public LoginResponse CreateToken(User user)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var expires = now + JwtOptions.Lifetime;

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = JwtOptions.Issuer,
            Audience = JwtOptions.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            Claims = new Dictionary<string, object> { [JwtRegisteredClaimNames.Sub] = user.Id.ToString() },
            SigningCredentials = new SigningCredentials(KeyFor(options.Value), SecurityAlgorithms.HmacSha256),
        });

        return new LoginResponse(token, expires);
    }
}
