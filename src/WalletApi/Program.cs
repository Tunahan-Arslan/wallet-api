using Microsoft.EntityFrameworkCore;
using WalletApi.Common;
using WalletApi.Data;

var builder = WebApplication.CreateBuilder(args);

// Read inside the lambda, so that configuration added by the test host is seen.
builder.Services.AddDbContext<AppDbContext>((services, options) =>
    options.UseSqlServer(services.GetRequiredService<IConfiguration>().GetConnectionString("Default")));

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

var app = builder.Build();

// Fail at startup with a clear message instead of on the first request.
if (string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Default")))
{
    throw new InvalidOperationException(
        "Connection string 'Default' is not set. Set it with user-secrets or the " +
        "ConnectionStrings__Default environment variable.");
}

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapHealthChecks("/api/health");

app.Run();
