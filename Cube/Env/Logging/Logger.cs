using Cube.Core;
using Microsoft.Extensions.Logging;

namespace Cube.Env.Logging;

[Shared]
public sealed class Logger : Component<Logger>, IHasDefaultInstance<Logger>, ILogger
{
    public const string DefaultCategory = "Cube";

    readonly ILogger logger;

    public Logger(ILoggerFactory factory)
    {
        Factory = factory;
        logger = factory.CreateLogger(DefaultCategory);
    }

    public static Logger GetDefaultInstance() => new(LoggingConfiguration.Resolve().Factory);

    public ILoggerFactory Factory { get; }

    public ILogger<T> For<T>() => Factory.CreateLogger<T>();

    public ILogger For(string category) => Factory.CreateLogger(category);

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => logger.BeginScope(state);

    public bool IsEnabled(LogLevel logLevel) => logger.IsEnabled(logLevel);

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        logger.Log(logLevel, eventId, state, exception, formatter);
}
