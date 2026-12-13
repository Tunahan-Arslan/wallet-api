using System.Net;
using Microsoft.AspNetCore.Hosting;
using WalletApi.Features.Auth;
using WalletApi.IntegrationTests.Infrastructure;

namespace WalletApi.IntegrationTests;

public class RateLimitTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/api/auth/login")]
    [InlineData("/api/auth/register")]
    public async Task The_sixth_request_within_a_minute_is_refused(string path)
    {
        // The real limit, not the raised one of the other tests.
        await using var api = factory.WithWebHostBuilder(
            builder => builder.UseSetting(AuthSetup.PermitsPerMinuteKey, "5"));
        var client = api.CreateClient();

        async Task<HttpResponseMessage> SendAsync() => path.EndsWith("login", StringComparison.Ordinal)
            ? await client.LoginAsync(ApiClientExtensions.NewEmail())
            : await client.RegisterAsync(ApiClientExtensions.NewEmail());

        for (var i = 0; i < 5; i++)
        {
            Assert.NotEqual(HttpStatusCode.TooManyRequests, (await SendAsync()).StatusCode);
        }

        var sixth = await SendAsync();

        Assert.Equal(HttpStatusCode.TooManyRequests, sixth.StatusCode);
        Assert.NotNull(sixth.Headers.RetryAfter);
    }
}
