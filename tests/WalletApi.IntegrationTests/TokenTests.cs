using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using WalletApi.Features.Auth;
using WalletApi.IntegrationTests.Infrastructure;

namespace WalletApi.IntegrationTests;

public class TokenTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<HttpStatusCode> GetWalletStatusAsync(string? token)
    {
        var client = factory.CreateClient();
        if (token is not null)
        {
            client.UseToken(token);
        }

        return (await client.GetAsync("/api/wallet")).StatusCode;
    }

    private static async Task<string> RegisterAndLoginAsync(HttpClient client)
    {
        var email = ApiClientExtensions.NewEmail();
        await client.RegisterAsync(email);
        var login = await (await client.LoginAsync(email)).Content.ReadFromJsonAsync<LoginResponse>();
        return login!.AccessToken;
    }

    [Fact]
    public async Task The_wallet_needs_a_token() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await GetWalletStatusAsync(null));

    [Fact]
    public async Task A_token_with_a_changed_payload_is_rejected()
    {
        var first = (await RegisterAndLoginAsync(factory.CreateClient())).Split('.');
        var second = (await RegisterAndLoginAsync(factory.CreateClient())).Split('.');

        // Another user's payload under the first token's signature.
        var forged = $"{first[0]}.{second[1]}.{first[2]}";

        Assert.Equal(HttpStatusCode.Unauthorized, await GetWalletStatusAsync(forged));
    }

    [Fact]
    public async Task A_token_signed_with_another_key_is_rejected()
    {
        await using var other = factory.WithWebHostBuilder(
            builder => builder.UseSetting("Jwt:SigningKey", new string('x', 48)));

        var token = await RegisterAndLoginAsync(other.CreateClient());

        Assert.Equal(HttpStatusCode.Unauthorized, await GetWalletStatusAsync(token));
    }

    [Fact]
    public async Task An_expired_token_is_rejected()
    {
        var clock = new AdjustableClock();
        clock.Advance(-JwtOptions.Lifetime - TimeSpan.FromMinutes(5));
        await using var past = clock.ApplyTo(factory);

        var token = await RegisterAndLoginAsync(past.CreateClient());

        Assert.Equal(HttpStatusCode.Unauthorized, await GetWalletStatusAsync(token));
    }

    [Fact]
    public async Task Each_user_sees_only_their_own_wallet()
    {
        var alice = factory.CreateClient();
        var bob = factory.CreateClient();

        var aliceWallet = await alice.SignUpAsync();
        var bobWallet = await bob.SignUpAsync();

        Assert.NotEqual(aliceWallet, bobWallet);
        Assert.Equal(aliceWallet, (await alice.GetWalletAsync())!.WalletId);
        Assert.Equal(bobWallet, (await bob.GetWalletAsync())!.WalletId);
    }
}
