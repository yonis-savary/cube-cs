using Cube.Env.Logging;
using Microsoft.Extensions.Logging;

namespace Cube.Tests.Env.Logging;

public sealed record LoggedLine(string Category, LogLevel Level, string Message, Exception? Exception);

public sealed class ListLoggerProvider : ILoggerProvider
{
    readonly List<LoggedLine> lines = [];
    readonly Lock linesLock = new();

    public IReadOnlyList<LoggedLine> Lines
    {
        get
        {
            lock (linesLock)
                return [.. lines];
        }
    }

    public static (Logger Logger, ListLoggerProvider Provider) CreateLogger()
    {
        var provider = new ListLoggerProvider();
        return (new Logger(LoggerFactory.Create(builder => builder.AddProvider(provider))), provider);
    }

    public ILogger CreateLogger(string categoryName) => new ListLogger(this, categoryName);

    public void Dispose() { }

    void Add(LoggedLine line)
    {
        lock (linesLock)
            lines.Add(line);
    }

    sealed class ListLogger(ListLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            provider.Add(new LoggedLine(category, logLevel, formatter(state, exception), exception));
    }
}
