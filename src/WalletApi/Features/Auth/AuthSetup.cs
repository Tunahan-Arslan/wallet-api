using System.Globalization;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using WalletApi.Domain;

namespace WalletApi.Features.Auth;

public static class AuthSetup
{
    public const string LoginRateLimit = "login";
    public const string RegisterRateLimit = "register";

    /// <summary>Configuration key for the number of requests one IP may make per minute.</summary>
    public const string PermitsPerMinuteKey = "RateLimit:AuthPermitsPerMinute";

    public static IServiceCollection AddWalletAuth(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddSingleton<TokenService>();
        services.AddScoped<AuthService>();

        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.Section)
            .Validate(
                jwt => Encoding.UTF8.GetByteCount(jwt.SigningKey) >= 32,
                "Jwt:SigningKey must be set to at least 32 bytes. Use user-secrets or the Jwt__SigningKey " +
                "environment variable.")
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
            {
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = JwtOptions.Issuer,
                    ValidAudience = JwtOptions.Audience,
                    IssuerSigningKey = TokenService.KeyFor(jwt.Value),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
            });

        // Secure by default: an endpoint needs a login unless it says [AllowAnonymous].
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                return ValueTask.CompletedTask;
            };
            options.AddPerIpPolicy(LoginRateLimit);
            options.AddPerIpPolicy(RegisterRateLimit);
        });

        return services;
    }

    private static void AddPerIpPolicy(this RateLimiterOptions options, string name) =>
        options.AddPolicy(name, context =>
        {
            var permits = context.RequestServices.GetRequiredService<IConfiguration>()
                .GetValue(PermitsPerMinuteKey, 5);

            return RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permits,
                    Window = TimeSpan.FromMinutes(1),
                });
        });
}
