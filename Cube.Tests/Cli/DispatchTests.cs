using Cube.Env;
using Cube.Events;

namespace Cube.Tests.Cli;

public sealed class PostDeployment(Storage storage) : Event
{
    public Storage Storage { get; } = storage;
}

public sealed class CacheWarmed : Event;

public sealed class DispatchTests
{
    [Theory]
    [InlineData("PostDeployment")]
    [InlineData("Cli.PostDeployment")]
    [InlineData("Cube.Tests.Cli.PostDeployment")]
    public void DispatchesAnEventFoundByItsNameOrItsEnd(string name)
    {
        var dispatched = new List<PostDeployment>();
        var dispatcher = new EventDispatcher().On<PostDeployment>(dispatched.Add);

        var (status, _, _) = EventDispatcher.WithInstance(dispatcher, () => CommandLineTests.Run("cube:dispatch", "-e", name));

        Assert.Equal(0, status);
        Assert.Same(Storage.Instance, Assert.Single(dispatched).Storage);
    }

    [Fact]
    public void AnEventIsNeeded()
    {
        var (status, _, error) = CommandLineTests.Run("cube:dispatch");

        Assert.Equal(1, status);
        Assert.Contains("(-e|--event)", error);
    }

    [Fact]
    public void AnUnknownEventIsRefused()
    {
        var (status, _, error) = CommandLineTests.Run("cube:dispatch", "--event", "Deployment");

        Assert.Equal(2, status);
        Assert.Contains("No Event class found for [Deployment]", error);
    }

    [Fact]
    public void AnAmbiguousNameListsItsCandidates()
    {
        var (status, _, error) = CommandLineTests.Run("cube:dispatch", "-e", "CacheWarmed");

        Assert.Equal(2, status);
        Assert.Contains("[CacheWarmed] matches several Event classes", error);
        Assert.Contains("Cube.Tests.Cli.CacheWarmed", error);
        Assert.Contains("Cube.Tests.Cli.Warmups.CacheWarmed", error);
    }
}
