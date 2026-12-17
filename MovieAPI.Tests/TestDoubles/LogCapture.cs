using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MovieAPI.Tests.TestDoubles;

internal sealed class LogCapture(string environment) : ILoggerProvider, ILogger
{
    public sealed record Entry(LogLevel Level, string Message, IReadOnlyDictionary<string, object?> Fields);
    public List<Entry> Entries { get; } = [];

    public void Configure(ILoggingBuilder builder)
    {
        var settings = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json")
            .AddJsonFile($"appsettings.{environment}.json", optional: true)
            .Build();
        builder.AddConfiguration(settings.GetSection("Logging")).AddProvider(this);
    }

    public ILogger CreateLogger(string categoryName) => this;
    public bool IsEnabled(LogLevel logLevel) => true;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        var fields = state as IEnumerable<KeyValuePair<string, object?>>;
        Entries.Add(new Entry(logLevel, formatter(state, exception), fields?.ToDictionary() ?? []));
    }
    public void Dispose() { }
}
