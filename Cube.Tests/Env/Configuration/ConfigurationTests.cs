using Cube.Env.Configuration;

namespace Cube.Tests.Env.Configuration;

using Configuration = Cube.Env.Configuration.Configuration;

public sealed class MailConfiguration(string host = "localhost", int port = 25) : ConfigurationElement<MailConfiguration>
{
    public string Host { get; } = host;
    public int Port { get; } = port;
}

public sealed class RequiredConfiguration(string apiKey) : ConfigurationElement<RequiredConfiguration>
{
    public string ApiKey { get; } = apiKey;
}

public sealed class DiscoveredConfiguration : ConfigurationElement<DiscoveredConfiguration>;

public sealed class TestConfigurationSource : ConfigurationSource
{
    public override IEnumerable<ConfigurationElement> GetElements()
    {
        yield return new DiscoveredConfiguration();
        yield return new MailConfiguration("smtp.example.org");
    }
}

public abstract class OtherConfigurationSource : ConfigurationSource;

public class ConfigurationTests
{
    [Fact]
    public void ResolveReturnsTheConfiguredElement()
    {
        var configuration = new Configuration(new MailConfiguration("smtp.example.org", 587));

        var mail = MailConfiguration.Resolve(configuration);

        Assert.Equal("smtp.example.org", mail.Host);
        Assert.Equal(587, mail.Port);
    }

    [Fact]
    public void ResolveFallsBackToTheGivenDefaultThenToTheConstructorDefaults()
    {
        var empty = new Configuration();

        Assert.Equal("fallback", MailConfiguration.Resolve(empty, new MailConfiguration("fallback")).Host);
        Assert.Equal("localhost", MailConfiguration.Resolve(empty).Host);
    }

    [Fact]
    public void ResolveReadsTheAmbientConfigurationByDefault()
    {
        var host = Configuration.WithInstance(
            new Configuration(new MailConfiguration("ambient")),
            () => MailConfiguration.Resolve().Host);

        Assert.Equal("ambient", host);
    }

    [Fact]
    public void AnElementWithRequiredOptionsCannotFallBackToDefaults()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => RequiredConfiguration.Resolve(new Configuration()));

        Assert.Contains("[RequiredConfiguration]", exception.Message);
    }

    [Fact]
    public void TheLastElementOfAClassWins()
    {
        var configuration = new Configuration(new MailConfiguration("first"), new MailConfiguration("second"));

        Assert.Equal("second", configuration.Find<MailConfiguration>()?.Host);
    }

    [Fact]
    public void TheDefaultInstanceReadsTheOnlyDiscoveredSource()
    {
        var configuration = Configuration.GetDefaultInstance();

        Assert.NotNull(configuration.Find<DiscoveredConfiguration>());
        Assert.Equal("smtp.example.org", configuration.Find<MailConfiguration>()?.Host);
    }

    [Fact]
    public void NoSourceGivesAnEmptyConfiguration()
    {
        Assert.Null(Configuration.FromSources([]).Find<MailConfiguration>());
    }

    [Fact]
    public void SeveralSourcesAreRefused()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => Configuration.FromSources([typeof(TestConfigurationSource), typeof(OtherConfigurationSource)]));

        Assert.Contains(nameof(TestConfigurationSource), exception.Message);
        Assert.Contains(nameof(OtherConfigurationSource), exception.Message);
    }
}
