using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Xunit;

namespace MovieAPI.Tests.TestDoubles;

internal sealed class LogCapture(string environment) : ILoggerProvider, ILogger
{
    public sealed record Entry(LogLevel Level, string Message, IReadOnlyDictionary<string, object?> Fields)
    {
        public string Operation => Assert.IsType<string>(Fields["Operation"]);

        public void AssertStandardFields(string category)
        {
            Assert.Equal(category, Fields["Category"]);
            foreach (var field in new[] { "Title", "SourceClass", "Operation", "Outcome", "TraceId" })
                Assert.NotEmpty(Assert.IsType<string>(Fields[field]));
            var timestamp = Assert.IsType<string>(Fields["TimestampUtc"]);
            Assert.EndsWith("Z", timestamp);
            Assert.True(DateTimeOffset.TryParse(timestamp, out _));
            if (Fields["ElapsedMs"] is { } elapsed)
                Assert.True(Assert.IsType<double>(elapsed) >= 0);
        }
    }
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
