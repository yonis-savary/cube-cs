using Cube.Core;

namespace Cube.Tests.Core;

public sealed record ScopedValue(string Name);

public class ScopeTests
{
    [Fact]
    public void RunOpensAChildScopeAndRestoresTheCurrentOne()
    {
        var before = Scope.Current;

        var inside = Scope.Run(() => Scope.Current);

        Assert.NotSame(before, inside);
        Assert.Same(before, Scope.Current);
    }

    [Fact]
    public void BeginOpensAChildScopeUntilDisposed()
    {
        var before = Scope.Current;

        var ending = Scope.Begin();
        var inside = Scope.Current;
        inside.Provide(new ScopedValue("begun"));
        ending.Dispose();

        Assert.NotSame(before, inside);
        Assert.Same(before, Scope.Current);
        Assert.Null(Scope.Current.Find(typeof(ScopedValue)));
    }

    [Fact]
    public void ApplicationIsTheCurrentScopeOutsideAnyRun()
    {
        Assert.True(Scope.Current.IsApplication);
        Assert.False(Scope.Run(() => Scope.Current.IsApplication));
    }

    [Fact]
    public void AProvidedValueIsSeenByChildScopesOnly()
    {
        Scope.Run(() =>
        {
            Scope.Current.Provide(new ScopedValue("parent"));

            Assert.Equal("parent", Scope.Run(() => (Scope.Current.Find(typeof(ScopedValue)) as ScopedValue)?.Name));
        });

        Assert.Null(Scope.Current.Find(typeof(ScopedValue)));
    }

    [Fact]
    public void AChildScopeProvidingTheSameTypeShadowsItsParent()
    {
        var found = Scope.Run(() =>
        {
            Scope.Current.Provide(new ScopedValue("parent"));
            return Scope.Run(() =>
            {
                Scope.Current.Provide(new ScopedValue("child"));
                return Scope.Current.Find(typeof(ScopedValue));
            });
        });

        Assert.Equal(new ScopedValue("child"), found);
    }

    [Fact]
    public void FindLeavesTheBoundaryAndItsAncestorsOut()
    {
        var (fromChild, fromBoundary) = Scope.Run(() =>
        {
            Scope.Current.Provide(new ScopedValue("request"));
            var boundary = Scope.Current;
            return Scope.Run(() => (
                Scope.Current.Find(typeof(ScopedValue), boundary),
                boundary.Find(typeof(ScopedValue), boundary)));
        });

        Assert.Null(fromChild);
        Assert.Equal(new ScopedValue("request"), fromBoundary);
    }

    [Fact]
    public void GetOrAddBuildsOnce()
    {
        var calls = 0;

        var (first, second) = Scope.Run(() => (
            Scope.Current.GetOrAdd(typeof(ScopedValue), () => new ScopedValue($"call {++calls}")),
            Scope.Current.GetOrAdd(typeof(ScopedValue), () => new ScopedValue($"call {++calls}"))));

        Assert.Same(first, second);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task RunAsyncKeepsItsScopeAcrossAwaitsAndIsolatesConcurrentFlows()
    {
        async Task<string?> ProvideThenRead(string name) => await Scope.RunAsync(async () =>
        {
            Scope.Current.Provide(new ScopedValue(name));
            await Task.Delay(50, TestContext.Current.CancellationToken);
            return (Scope.Current.Find(typeof(ScopedValue)) as ScopedValue)?.Name;
        });

        var names = await Task.WhenAll(ProvideThenRead("alice"), ProvideThenRead("bob"));

        Assert.Equal(["alice", "bob"], names);
    }
}
