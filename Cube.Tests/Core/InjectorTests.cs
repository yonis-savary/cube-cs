using Cube.Core;
using Cube.Env.Configuration;

namespace Cube.Tests.Core;

public sealed class Engine;

public sealed class Car(Engine engine)
{
    public Engine Engine { get; } = engine;
}

public sealed class TwoConstructors
{
    public string Used { get; }

    public TwoConstructors() => Used = "empty";

    public TwoConstructors(Engine engine) => Used = "with engine";
}

public sealed class WithDefaults(int retries = 3, string? label = null, Engine? engine = null)
{
    public int Retries { get; } = retries;
    public string? Label { get; } = label;
    public Engine? Engine { get; } = engine;
}

public interface IPaymentGateway;

public sealed class StripeGateway : IPaymentGateway;

public sealed class NeedsGateway(IPaymentGateway gateway)
{
    public IPaymentGateway Gateway { get; } = gateway;
}

public sealed class NeedsCaller(string caller)
{
    public string Caller { get; } = caller;
}

public interface IInjectedPlugin;

public sealed class FirstPlugin : IInjectedPlugin;

public sealed class SecondPlugin : IInjectedPlugin;

public sealed class PluginHost(params IInjectedPlugin[] plugins)
{
    public IInjectedPlugin[] Plugins { get; } = plugins;
}

public sealed class NeedsAString(string name)
{
    public string Name { get; } = name;
}

public sealed class InjectedConfiguration(string value = "default") : ConfigurationElement<InjectedConfiguration>
{
    public string Value { get; } = value;
}

public sealed class NeedsConfiguration(InjectedConfiguration configuration)
{
    public InjectedConfiguration Configuration { get; } = configuration;
}

public sealed class NeedsComponent(SharedService shared)
{
    public SharedService Shared { get; } = shared;
}

public sealed class ProvidedInScope;

public class InjectorTests
{
    public static string Greet(Engine engine, string name, int times = 1) => $"{name} x{times}";

    [Fact]
    public void InstanciateBuildsDependenciesRecursively()
    {
        Assert.IsType<Engine>(new Injector().Instanciate<Car>().Engine);
    }

    [Fact]
    public void InstanciatePicksTheConstructorWithTheMostParameters()
    {
        Assert.Equal("with engine", new Injector().Instanciate<TwoConstructors>().Used);
    }

    [Fact]
    public void InstanciatePassesGivenArgumentsByPosition()
    {
        var engine = new Engine();

        Assert.Same(engine, new Injector().Instanciate<Car>(engine).Engine);
    }

    [Fact]
    public void AnOptionalClassParameterIsStillBuiltAndAPrimitiveOneTakesItsDefault()
    {
        var built = new Injector().Instanciate<WithDefaults>();

        Assert.Equal(3, built.Retries);
        Assert.Null(built.Label);
        Assert.NotNull(built.Engine);
    }

    [Fact]
    public void AProvidedValueWins()
    {
        var engine = new Engine();

        Assert.Same(engine, new Injector().Provide(engine).Instanciate<Car>().Engine);
    }

    [Fact]
    public void AProvidedFactoryReceivesTheRequestingClass()
    {
        var injector = new Injector().ProvideFactory(caller => caller?.Name ?? "none");

        Assert.Equal(nameof(NeedsCaller), injector.Instanciate<NeedsCaller>().Caller);
    }

    [Fact]
    public void AnInterfaceIsResolvedThroughTheProvidedImplementation()
    {
        var injector = new Injector().Provide<IPaymentGateway, StripeGateway>();

        Assert.IsType<StripeGateway>(injector.Instanciate<NeedsGateway>().Gateway);
    }

    [Fact]
    public void ProvidingATypeAsItselfIsRefused()
    {
        Assert.Throws<ArgumentException>(() => new Injector().Provide<Engine, Engine>());
    }

    [Fact]
    public void AVariadicParameterReceivesEveryImplementation()
    {
        var plugins = new Injector().Instanciate<PluginHost>().Plugins;

        Assert.Equal([typeof(FirstPlugin), typeof(SecondPlugin)], plugins.Select(plugin => plugin.GetType()).OrderBy(type => type.Name).ToArray());
    }

    [Fact]
    public void AProvidedVariadicValueWins()
    {
        var only = new SecondPlugin();

        var plugins = new Injector().ProvideVariadic<IInjectedPlugin>([only]).Instanciate<PluginHost>().Plugins;

        Assert.Equal([only], plugins);
    }

    [Fact]
    public void AComponentParameterReceivesItsAmbientInstance()
    {
        Assert.Same(SharedService.Instance, new Injector().Instanciate<NeedsComponent>().Shared);
    }

    [Fact]
    public void AConfigurationElementParameterIsResolvedFromTheConfiguration()
    {
        var resolved = Configuration.WithInstance(
            new Configuration(new InjectedConfiguration("configured")),
            () => new Injector().Instanciate<NeedsConfiguration>().Configuration.Value);

        Assert.Equal("configured", resolved);
    }

    [Fact]
    public void AnUnconfiguredElementFallsBackToItsDefaults()
    {
        var resolved = Configuration.WithInstance(
            new Configuration(),
            () => new Injector().Instanciate<NeedsConfiguration>().Configuration.Value);

        Assert.Equal("default", resolved);
    }

    [Fact]
    public void AValueProvidedInTheScopeIsInjected()
    {
        var provided = new ProvidedInScope();

        var injected = Scope.Run(() =>
        {
            Scope.Current.Provide(provided);
            return new Injector().GetDependencies(typeof(Func<ProvidedInScope, ProvidedInScope>).GetMethod("Invoke")!)[0];
        });

        Assert.Same(provided, injected);
    }

    [Fact]
    public void GetDependenciesMixesGivenValuesAndResolvedOnes()
    {
        var method = typeof(InjectorTests).GetMethod(nameof(Greet))!;
        var engine = new Engine();

        var dependencies = new Injector().GetDependencies(method, [engine, "Ada"]);

        Assert.Equal([engine, "Ada", 1], dependencies);
    }

    [Fact]
    public void AMisplacedGivenValueIsReportedWithItsPosition()
    {
        var method = typeof(InjectorTests).GetMethod(nameof(Greet))!;

        var exception = Assert.Throws<InvalidOperationException>(() => new Injector().GetDependencies(method, ["Ada"]));

        Assert.Contains("[engine]", exception.Message);
        Assert.Contains("position 0", exception.Message);
    }

    [Fact]
    public void AnUnresolvableParameterIsReportedWithItsNameAndType()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => new Injector().Instanciate<NeedsAString>());

        Assert.Contains("[name]", exception.Message);
        Assert.Contains("[String]", exception.Message);
    }

    [Fact]
    public void TheDefaultInjectorIsSharedAndSwappable()
    {
        var replacement = new Injector();

        Assert.Same(Injector.Instance, Scope.Run(() => Injector.Instance));
        Assert.Same(replacement, Injector.WithInstance(replacement, () => Injector.Instance));
    }
}
