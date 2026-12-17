using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MovieAPI.Tests.TestDoubles;

internal sealed class LogCapture(string environment) : ILoggerProvider, ILogger
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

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
        Func<TState, Exception?, string> formatter) => Entries.Add((logLevel, formatter(state, exception)));
    public void Dispose() { }
}
