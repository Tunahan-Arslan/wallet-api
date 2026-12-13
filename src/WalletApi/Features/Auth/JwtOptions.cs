namespace WalletApi.Features.Auth;

public sealed class JwtOptions
{
    public const string Section = "Jwt";
    public const string Issuer = "wallet-api";
    public const string Audience = "wallet-api";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(60);

    /// <summary>Secret for HS256, at least 32 bytes. From user-secrets or an environment variable.</summary>
    public string SigningKey { get; set; } = "";
}
