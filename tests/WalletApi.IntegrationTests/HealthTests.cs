using System.Net;
using Microsoft.AspNetCore.Hosting;
using WalletApi.IntegrationTests.Infrastructure;

namespace WalletApi.IntegrationTests;

public class HealthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Health_is_healthy_when_the_database_is_reachable()
    {
        var response = await factory.CreateClient().GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Health_is_unavailable_when_the_database_is_missing()
    {
        // A database that was never created: the server is up, but the API cannot use it.
        var missing = ApiFactory.ConnectionStringFor($"WalletApi_Missing_{Guid.NewGuid():N}");
        await using var broken = factory.WithWebHostBuilder(
            builder => builder.UseSetting("ConnectionStrings:Default", missing));

        var response = await broken.CreateClient().GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_routes_answer_with_problem_details()
    {
        var client = factory.CreateClient();
        await client.SignUpAsync();

        var response = await client.GetAsync("/api/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Unknown_routes_do_not_reveal_anything_without_a_login()
    {
        var response = await factory.CreateClient().GetAsync("/api/does-not-exist");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
