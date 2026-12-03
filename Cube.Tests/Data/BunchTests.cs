using Cube.Data;
using Cube.Data.Sql.Builders;

namespace Cube.Tests.Data;

public sealed class BunchTests
{
    [Fact]
    public void ChainsTransformationsInTheOrderTheyRun()
    {
        var total = Bunch.Of(1, 2, 3, 4, 5)
            .Filter(value => value % 2 == 1)
            .Map(value => value * 10)
            .Reduce((sum, value) => sum + value, 0);

        Assert.Equal(90, total);
    }

    [Fact]
    public void FilterWithoutPredicateDropsNullsAndDefaults()
    {
        Assert.Equal(["a", "b"], Bunch.Of<string?>("a", null, "b").Filter());
        Assert.Equal([1, 2], Bunch.Of(0, 1, 0, 2).Filter());
    }

    [Fact]
    public void GroupsByAKey()
    {
        var groups = Bunch.Of("apple", "avocado", "banana").GroupBy(word => word[0]);

        Assert.Equal(["apple", "avocado"], groups['a']);
        Assert.Equal(["banana"], groups['b']);
    }

    [Fact]
    public void PartitionsOnAPredicate()
    {
        var (even, odd) = Bunch.Range(5).PartitionFilter(value => value % 2 == 0);

        Assert.Equal([0, 2, 4], even);
        Assert.Equal([1, 3], odd);
    }

    [Fact]
    public void BuildsRanges()
    {
        Assert.Equal([0, 1, 2], Bunch.Range(3));
        Assert.Equal([2, 4, 6], Bunch.RangeFrom(2, 6, 2));
        Assert.Empty(Bunch.RangeFrom(5, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Bunch.RangeFrom(0, 5, 0));
    }

    [Fact]
    public void AddsAndRemovesWithoutChangingTheOriginal()
    {
        var original = Bunch.Of(2, 3);

        Assert.Equal([2, 3, 4], original.Push(4));
        Assert.Equal([1, 2, 3], original.Unshift(1));
        Assert.Equal([2], original.Pop());
        Assert.Equal([3], original.Shift());
        Assert.Equal([2, 3], original);
    }

    [Fact]
    public void FindsValuesAndIndexes()
    {
        var values = Bunch.Of(5, 8, 13, 8);

        Assert.Equal(8, values.First(value => value > 5));
        Assert.Equal(1, values.FirstIndex(value => value == 8));
        Assert.Equal(3, values.LastIndex(value => value == 8));
        Assert.Equal(13, values.At(-2));
        Assert.Equal(0, values.At(10));
        Assert.True(values.Has(13));
        Assert.False(values.Has(21));
    }

    [Fact]
    public void SlicesChunksAndDiffs()
    {
        var values = Bunch.Range(7);

        Assert.Equal([2, 3], values.Slice(2, 2));
        Assert.Equal([5, 6], values.Slice(-2));
        Assert.Equal([[0, 1, 2], [3, 4, 5], [6]], values.Chunk(3).Map(chunk => chunk.ToArray()));
        Assert.Equal([0, 6], values.Diff(Bunch.RangeFrom(1, 5)));
    }

    [Fact]
    public void AggregatesNumbers()
    {
        var prices = Bunch.Of(12.5m, 7.5m, 30m);

        Assert.Equal(50m, prices.Sum(price => price));
        Assert.Equal(7.5m, prices.Min());
        Assert.Equal(30m, prices.Max());
        Assert.Null(Bunch.Of<int>().Average(value => value));
        Assert.Equal("12.5,7.5,30", prices.Join());
    }

    [Fact]
    public void FindsEveryClassThatExtendsAType()
    {
        var builders = Bunch.FromExtends<QueryBuilder>().Map(builder => builder.GetType());

        Assert.Contains(typeof(SqliteBuilder), builders);
        Assert.Contains(typeof(MySqlBuilder), builders);
        Assert.Contains(typeof(PostgresBuilder), builders);
    }
}
