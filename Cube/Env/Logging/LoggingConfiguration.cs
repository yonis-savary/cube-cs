using Cube.Env.Configuration;
using Microsoft.Extensions.Logging;

namespace Cube.Env.Logging;

public sealed class LoggingConfiguration(ILoggerFactory? factory = null) : ConfigurationElement<LoggingConfiguration>
{
    public ILoggerFactory Factory { get; } = factory ?? CreateDefaultFactory();

    public static ILoggerFactory CreateDefaultFactory() => LoggerFactory.Create(builder => builder
        .SetMinimumLevel(LogLevel.Information)
        .AddFilter("Microsoft.AspNetCore", LogLevel.Warning)
        .AddSimpleConsole(console =>
        {
            console.SingleLine = true;
            console.TimestampFormat = "yyyy-MM-dd HH:mm:ss.fff ";
            console.UseUtcTimestamp = true;
        }));
}
