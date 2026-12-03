using Cube.Core;

namespace Cube.Tests.Core;

public abstract class AutoloadedBase;

public sealed class FirstAutoloaded : AutoloadedBase;

public sealed class SecondAutoloaded : AutoloadedBase;

public abstract class AbstractAutoloaded : AutoloadedBase;

public interface IAutoloadedContract;

public interface IGenericAutoloadedContract<T>;

public sealed class ContractAutoloaded : IAutoloadedContract, IGenericAutoloadedContract<int>;

public abstract class GenericAutoloadedBase<T>;

public sealed class ClosedGenericAutoloaded : GenericAutoloadedBase<string>;

public class AutoloaderTests
{
    [Fact]
    public void AssembliesHoldCubeAndTheEntryAssembly()
    {
        var names = Autoloader.Assemblies.Select(assembly => assembly.GetName().Name).ToArray();

        Assert.Contains("Cube", names);
        Assert.Contains("Cube.Tests", names);
    }

    [Fact]
    public void AssembliesLeaveOutTheOnesThatDoNotUseCube()
    {
        Assert.DoesNotContain(Autoloader.Assemblies, assembly => assembly.GetName().Name!.StartsWith("xunit"));
    }

    [Fact]
    public void ClassesThatExtendsReturnsConcreteSubclassesOnly()
    {
        var classes = Autoloader.ClassesThatExtends<AutoloadedBase>().ToArray();

        Assert.Equal([typeof(FirstAutoloaded), typeof(SecondAutoloaded)], classes.OrderBy(type => type.Name).ToArray());
    }

    [Fact]
    public void ClassesThatExtendsAcceptsAGenericDefinition()
    {
        Assert.Equal([typeof(ClosedGenericAutoloaded)], Autoloader.ClassesThatExtends(typeof(GenericAutoloadedBase<>)).ToArray());
    }

    [Fact]
    public void ClassesThatImplementsAcceptsPlainAndGenericInterfaces()
    {
        Assert.Equal([typeof(ContractAutoloaded)], Autoloader.ClassesThatImplements<IAutoloadedContract>().ToArray());
        Assert.Equal([typeof(ContractAutoloaded)], Autoloader.ClassesThatImplements(typeof(IGenericAutoloadedContract<>)).ToArray());
    }

    [Fact]
    public void ExtendsIsFalseForTheTypeItself()
    {
        Assert.False(Autoloader.Extends(typeof(FirstAutoloaded), typeof(FirstAutoloaded)));
        Assert.True(Autoloader.Extends(typeof(FirstAutoloaded), typeof(AutoloadedBase)));
    }

    [Fact]
    public void ImplementsIsFalseForAClass()
    {
        Assert.False(Autoloader.Implements(typeof(FirstAutoloaded), typeof(AutoloadedBase)));
    }
}
