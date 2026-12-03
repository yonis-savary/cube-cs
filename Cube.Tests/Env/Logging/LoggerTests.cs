using Cube.Env.Configuration;
using Cube.Env.Logging;
using Microsoft.Extensions.Logging;

namespace Cube.Tests.Env.Logging;

using Configuration = Cube.Env.Configuration.Configuration;

public class LoggerTests
{
    [Fact]
    public void LoggerWritesTemplatedMessagesUnderTheCubeCategory()
    {
        var (logger, provider) = ListLoggerProvider.CreateLogger();

        logger.LogInformation("Order {Order} paid by {Customer}", 1042, "ada@example.org");

        var line = Assert.Single(provider.Lines);
        Assert.Equal(new LoggedLine(Logger.DefaultCategory, LogLevel.Information, "Order 1042 paid by ada@example.org", null), line);
    }

    [Fact]
    public void ForGivesALoggerPerCategory()
    {
        var (logger, provider) = ListLoggerProvider.CreateLogger();

        logger.For<LoggerTests>().LogWarning("typed");
        logger.For("payments").LogError(new InvalidOperationException("declined"), "untyped");

        Assert.Equal([typeof(LoggerTests).FullName!, "payments"], provider.Lines.Select(line => line.Category));
        Assert.IsType<InvalidOperationException>(provider.Lines[1].Exception);
    }

    [Fact]
    public void TheDefaultInstanceUsesTheConfiguredFactory()
    {
        var provider = new ListLoggerProvider();
        var configuration = new Configuration(new LoggingConfiguration(LoggerFactory.Create(builder => builder.AddProvider(provider))));

        Configuration.WithInstance(configuration, () => Logger.GetDefaultInstance().LogInformation("configured"));

        Assert.Equal("configured", Assert.Single(provider.Lines).Message);
    }

    [Fact]
    public void TheDefaultFactoryFiltersAspNetCoreBelowWarning()
    {
        using var factory = LoggingConfiguration.CreateDefaultFactory();

        Assert.False(factory.CreateLogger("Microsoft.AspNetCore.Hosting").IsEnabled(LogLevel.Information));
        Assert.True(factory.CreateLogger("Cube").IsEnabled(LogLevel.Information));
        Assert.False(factory.CreateLogger("Cube").IsEnabled(LogLevel.Debug));
    }

    [Fact]
    public void ALoggerIsInjectedLikeAnyComponent()
    {
        var (logger, _) = ListLoggerProvider.CreateLogger();

        var injected = Logger.WithInstance(logger, () => Cube.Core.Injector.Instance.Instanciate<NeedsLogger>());

        Assert.Same(logger, injected.Logger);
    }
}

public sealed class NeedsLogger(Logger logger)
{
    public Logger Logger { get; } = logger;
}
