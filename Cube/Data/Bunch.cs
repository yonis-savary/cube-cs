using System.Collections;
using Cube.Core;

namespace Cube.Data;

public static class Bunch
{
    public static Bunch<T> Wrap<T>(IEnumerable<T> values) => new(values);

    public static Bunch<T> Of<T>(params IEnumerable<T> values) => new(values);

    public static Bunch<T> Fill<T>(int count, T value) => new(Enumerable.Repeat(value, count));

    public static Bunch<int> Range(int length) => new(Enumerable.Range(0, length));

    public static Bunch<int> RangeFrom(int start, int end, int step = 1)
    {
        if (step <= 0)
            throw new ArgumentOutOfRangeException(nameof(step), step, "The step of a range must be positive");

        return new(Enumerable.Range(0, Math.Max(0, ((end - start) / step) + 1)).Select(index => start + (index * step)));
    }

    public static Bunch<TValue> FromValues<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> dictionary) => new(dictionary.Values);

    public static Bunch<TKey> FromKeys<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> dictionary) => new(dictionary.Keys);

    public static Bunch<string> FromExplode(string separator, string text) => new(text.Split(separator));

    public static Bunch<T> FromExtends<T>(params object?[] arguments) where T : class =>
        new(Autoloader.ClassesThatExtends<T>().Select(type => (T)Injector.Instance.Instanciate(type, arguments)));

    public static Bunch<T> FromImplements<T>(params object?[] arguments) where T : class =>
        new(Autoloader.ClassesThatImplements<T>().Select(type => (T)Injector.Instance.Instanciate(type, arguments)));
}

public sealed class Bunch<T> : IReadOnlyList<T>
{
    readonly T[] values;

    public Bunch(IEnumerable<T> values) => this.values = [.. values];

    public int Count => values.Length;

    public bool IsEmpty => values.Length == 0;

    public T this[int index] => values[index];

    public T? At(int index)
    {
        var position = index < 0 ? values.Length + index : index;
        return position >= 0 && position < values.Length ? values[position] : default;
    }

    public Bunch<TResult> Map<TResult>(Func<T, TResult> mapper) => new(values.Select(mapper));

    public Bunch<TResult> FlatMap<TResult>(Func<T, IEnumerable<TResult>> mapper) => new(values.SelectMany(mapper));

    public Bunch<T> Filter(Func<T, bool>? predicate = null) =>
        new(values.Where(predicate ?? (value => value is not null && !EqualityComparer<T>.Default.Equals(value, default!))));

    public Bunch<TResult> OnlyInstancesOf<TResult>() => new(values.OfType<TResult>());

    public (Bunch<T> Matching, Bunch<T> Others) PartitionFilter(Func<T, bool> predicate)
    {
        var lookup = values.ToLookup(predicate);
        return (new(lookup[true]), new(lookup[false]));
    }

    public Bunch<T> Diff(IEnumerable<T> others)
    {
        var excluded = others.ToHashSet();
        return new(values.Where(value => !excluded.Contains(value)));
    }

    public Bunch<T> When(bool condition, Func<Bunch<T>, Bunch<T>> callback) => condition ? callback(this) : this;

    public Dictionary<TKey, Bunch<T>> GroupBy<TKey>(Func<T, TKey> selector) where TKey : notnull =>
        values.GroupBy(selector).ToDictionary(group => group.Key, group => new Bunch<T>(group));

    public Dictionary<TKey, T> ToDictionary<TKey>(Func<T, TKey> selector) where TKey : notnull =>
        values.ToDictionary(selector);

    public Bunch<T> Merge(IEnumerable<T> others) => new(values.Concat(others));

    public Bunch<T> Sort(Comparison<T>? comparison = null) =>
        new(comparison is null ? values.Order() : values.Order(Comparer<T>.Create(comparison)));

    public Bunch<T> SortBy<TKey>(Func<T, TKey> selector, bool descending = false) =>
        new(descending ? values.OrderByDescending(selector) : values.OrderBy(selector));

    public Bunch<T> ForEach(Action<T> callback)
    {
        foreach (var value in values)
            callback(value);

        return this;
    }

    public bool Any(Func<T, bool>? predicate = null) => predicate is null ? values.Length > 0 : values.Any(predicate);

    public bool All(Func<T, bool> predicate) => values.All(predicate);

    public Bunch<T> Uniques() => new(values.Distinct());

    public Bunch<T> Push(params IEnumerable<T> added) => new(values.Concat(added));

    public Bunch<T> Unshift(params IEnumerable<T> added) => new(added.Concat(values));

    public Bunch<T> Pop(int count = 1) => new(values.SkipLast(count));

    public Bunch<T> Shift(int count = 1) => new(values.Skip(count));

    public string Join(string separator = ",") => string.Join(separator, values);

    public T? First(Func<T, bool>? predicate = null) => predicate is null ? values.FirstOrDefault() : values.FirstOrDefault(predicate);

    public int FirstIndex(Func<T, bool> predicate) => Array.FindIndex(values, value => predicate(value));

    public T? Last(Func<T, bool>? predicate = null) => predicate is null ? values.LastOrDefault() : values.LastOrDefault(predicate);

    public int LastIndex(Func<T, bool> predicate) => Array.FindLastIndex(values, value => predicate(value));

    public bool Has(T value) => values.Contains(value);

    public Bunch<T> Shuffle()
    {
        var shuffled = values.ToArray();
        Random.Shared.Shuffle(shuffled);
        return new(shuffled);
    }

    public TResult Reduce<TResult>(Func<TResult, T, TResult> reducer, TResult initial) => values.Aggregate(initial, reducer);

    public decimal Sum(Func<T, decimal> selector) => values.Sum(selector);

    public double Sum(Func<T, double> selector) => values.Sum(selector);

    public long Sum(Func<T, long> selector) => values.Sum(selector);

    public T? Min() => values.Length == 0 ? default : values.Min();

    public T? Max() => values.Length == 0 ? default : values.Max();

    public double? Average(Func<T, double> selector) => values.Length == 0 ? null : values.Average(selector);

    public Bunch<Bunch<T>> Chunk(int size) => new(values.Chunk(size).Select(chunk => new Bunch<T>(chunk)));

    public Bunch<T> Slice(int offset, int? length = null)
    {
        var skipped = values.Skip(offset < 0 ? Math.Max(0, values.Length + offset) : offset);
        return new(length is { } taken ? skipped.Take(taken) : skipped);
    }

    public Bunch<(T First, TOther Second)> Zip<TOther>(IEnumerable<TOther> others) => new(values.Zip(others));

    public T[] ToArray() => [.. values];

    public List<T> ToList() => [.. values];

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)values).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
