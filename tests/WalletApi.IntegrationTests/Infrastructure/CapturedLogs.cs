using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace WalletApi.IntegrationTests.Infrastructure;

/// <summary>Collects everything the API logs, through the same level filters as in a real run.</summary>
public sealed class CapturedLogs : ILoggerProvider
{
    public ConcurrentQueue<(LogLevel Level, string Category, string Text)> Entries { get; } = new();

    public IEnumerable<(LogLevel Level, string Category, string Text)> Errors =>
        Entries.Where(entry => entry.Level >= LogLevel.Error);

    public string AllText => string.Join(Environment.NewLine, Entries.Select(entry => entry.Text));

    /// <summary>A second API instance on the same database whose logs end up here.</summary>
    public WebApplicationFactory<Program> ApplyTo(ApiFactory factory) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureLogging(logging => logging.AddProvider(this)));

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public void Dispose()
    {
    }

    private sealed class Logger(CapturedLogs logs, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            logs.Entries.Enqueue((logLevel, category, $"{formatter(state, exception)} {exception}"));
    }
}
