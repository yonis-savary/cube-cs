using Cube.Core;

namespace Cube.Tests.Core;

public sealed class RequestScopedService : Component<RequestScopedService>;

[Shared]
public sealed class SharedService : Component<SharedService>;

public sealed class ServiceWithDependency(SharedService shared) : Component<ServiceWithDependency>
{
    public SharedService Shared { get; } = shared;
}

public sealed class ServiceWithDefaultInstance : Component<ServiceWithDefaultInstance>, IHasDefaultInstance<ServiceWithDefaultInstance>
{
    public string Origin { get; init; } = "constructor";

    public static ServiceWithDefaultInstance GetDefaultInstance() => new() { Origin = "default instance" };
}

public sealed class ServiceBuiltAtApplicationScope : Component<ServiceBuiltAtApplicationScope>;

public class ComponentTests
{
    [Fact]
    public void ARequestScopedComponentHasOneInstancePerScope()
    {
        var (first, again) = Scope.Run(() => (RequestScopedService.Instance, RequestScopedService.Instance));
        var other = Scope.Run(() => RequestScopedService.Instance);

        Assert.Same(first, again);
        Assert.NotSame(first, other);
    }

    [Fact]
    public void ASharedComponentHasOneInstanceForAllScopes()
    {
        Assert.Same(Scope.Run(() => SharedService.Instance), Scope.Run(() => SharedService.Instance));
    }

    [Fact]
    public void AnApplicationScopeInstanceDoesNotLeakIntoRequestScopes()
    {
        var atApplication = ServiceBuiltAtApplicationScope.Instance;

        Assert.NotSame(atApplication, Scope.Run(() => ServiceBuiltAtApplicationScope.Instance));
        Assert.Same(atApplication, ServiceBuiltAtApplicationScope.Instance);
    }

    [Fact]
    public void TheDefaultInstanceIsBuiltWithItsDependencies()
    {
        var service = Scope.Run(() => ServiceWithDependency.Instance);

        Assert.Same(SharedService.Instance, service.Shared);
    }

    [Fact]
    public void GetDefaultInstanceReplacesTheInjectorWhenImplemented()
    {
        Assert.Equal("default instance", Scope.Run(() => ServiceWithDefaultInstance.Instance.Origin));
    }

    [Fact]
    public void WithInstanceOverridesTheInstanceForTheCallbackOnly()
    {
        var replacement = new SharedService();

        var seen = SharedService.WithInstance(replacement, () => SharedService.Instance);

        Assert.Same(replacement, seen);
        Assert.NotSame(replacement, SharedService.Instance);
    }

    [Fact]
    public void AsGlobalInstanceIsWithInstanceOnItself()
    {
        var replacement = new SharedService();

        Assert.Same(replacement, replacement.AsGlobalInstance(() => SharedService.Instance));
    }

    [Fact]
    public async Task WithInstanceAsyncKeepsTheOverrideAcrossAwaits()
    {
        var replacement = new SharedService();

        var seen = await SharedService.WithInstanceAsync(replacement, async () =>
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            return SharedService.Instance;
        });

        Assert.Same(replacement, seen);
    }

    [Fact]
    public void HasInstanceTellsWhetherTheCurrentScopeAlreadyBuiltOne()
    {
        Scope.Run(() =>
        {
            Assert.False(RequestScopedService.HasInstance);
            _ = RequestScopedService.Instance;
            Assert.True(RequestScopedService.HasInstance);
        });
    }

    [Fact]
    public void SetInstanceReplacesTheInstanceOfTheCurrentScope()
    {
        var replacement = new RequestScopedService();

        var seen = Scope.Run(() =>
        {
            RequestScopedService.SetInstance(replacement);
            return RequestScopedService.Instance;
        });

        Assert.Same(replacement, seen);
    }
}
