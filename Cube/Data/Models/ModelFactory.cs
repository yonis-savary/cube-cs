using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Faker = Bogus.Faker;
using Randomizer = Bogus.Randomizer;
using Cube.Core;
using Cube.Data.Models.Relations;
using Cube.Data.Sql;

namespace Cube.Data.Models;

public abstract class ModelFactory
{
    static readonly ConcurrentDictionary<Type, Type> FactoryTypes = new();
    static readonly DateTime EarliestFakeDate = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    static readonly DateTime LatestFakeDate = new(2030, 12, 31, 0, 0, 0, DateTimeKind.Utc);
    const int UniqueAttempts = 100;

    int? seed;
    Faker? faker;
    RelationTree relationTree = RelationTree.From([]);
    Dictionary<string, ModelFactory> relationFactories = [];
    Dictionary<string, HashSet<object>> usedUniqueValues = [];

    public abstract Type ModelType { get; }

    protected Faker Faker => faker ??= seed is { } value ? new Faker { Random = new Randomizer(value) } : new Faker();

    public static ModelFactory For(Type modelType)
    {
        if (!Autoloader.Extends(modelType, typeof(Model<>)))
            throw new ArgumentException($"Cannot make a factory for [{modelType.FullName}]: it does not extend Model<TSelf>", nameof(modelType));

        return (ModelFactory)Activator.CreateInstance(FactoryTypes.GetOrAdd(modelType, FindFactoryType))!;
    }

    // A stable hash, unlike string.GetHashCode(): the same text seeds the same values in every process
    public static int SeedOf(string text) => BitConverter.ToInt32(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    protected virtual IReadOnlyDictionary<string, object?> Definition(Faker faker) => new Dictionary<string, object?>();

    protected virtual object? FakeValue(ModelField field, Database? database)
    {
        if (field.HasReference)
            return FakeReference(field, database);

        return field.IsUnique ? FakeUniqueValue(field) : FakeColumnValue(field);
    }

    internal Model MakeModel(IReadOnlyDictionary<string, object?>? overrides) =>
        FakeDependentRelations(Build(overrides, null), null);

    internal Model CreateModel(IReadOnlyDictionary<string, object?>? overrides, Database database)
    {
        var model = Build(overrides, database);
        model.SaveModel(database);
        return FakeDependentRelations(model, database);
    }

    internal ModelFactory CopyWith(int? newSeed, RelationTree newRelationTree)
    {
        var copy = (ModelFactory)MemberwiseClone();
        copy.seed = newSeed;
        copy.relationTree = newRelationTree;
        copy.faker = null;
        copy.relationFactories = [];
        copy.usedUniqueValues = [];
        return copy;
    }

    internal int? Seed => seed;

    internal RelationTree RelationTree => relationTree;

    static Type FindFactoryType(Type modelType)
    {
        var genericFactory = typeof(ModelFactory<>).MakeGenericType(modelType);
        return Autoloader.ClassesThatExtends<ModelFactory>().FirstOrDefault(genericFactory.IsAssignableFrom) ?? genericFactory;
    }

    Model Build(IReadOnlyDictionary<string, object?>? overrides, Database? database)
    {
        var values = new Dictionary<string, object?>(Definition(Faker));
        foreach (var (key, value) in overrides ?? new Dictionary<string, object?>())
            values[key] = value;

        var referencedModels = new Dictionary<string, Model>();
        foreach (var relation in GetRelations().Where(IsReferencedByTheModel))
        {
            // A given foreign key already names the related row, as when a parent makes its children
            if (overrides?.ContainsKey(relation.FromColumn) == true)
                continue;

            var related = BuildRelated(relation, null, database);
            referencedModels[relation.Name] = related;
            values[relation.FromColumn] = related.Get(relation.ToColumn);
        }

        var prototype = Model.Instanciate(ModelType);
        foreach (var field in prototype.GetFields().Values)
        {
            // A saved model leaves its key to the database, an example still needs one
            if (values.ContainsKey(field.Name) || database is not null && IsLeftToTheDatabase(prototype, field))
                continue;

            values[field.Name] = FakeValue(field, database);
        }

        var model = prototype.Fill(values);
        foreach (var (name, related) in referencedModels)
            model.SetReference(name, related);

        return model;
    }

    Model FakeDependentRelations(Model model, Database? database)
    {
        foreach (var relation in GetRelations().Where(relation => !IsReferencedByTheModel(relation)))
        {
            var related = BuildRelated(relation, new Dictionary<string, object?> { [relation.ToColumn] = model.Get(relation.FromColumn) }, database);
            model.SetReference(relation.Name, relation.HoldsMany ? new List<Model> { related } : related);
        }

        return model;
    }

    IEnumerable<Relation> GetRelations()
    {
        var prototype = Model.Instanciate(ModelType);
        return relationTree.Children.Keys.Select(prototype.GetRelation).ToList();
    }

    // A HasOne pointing to the key of its target is a foreign key held by the model: the target must exist first
    static bool IsReferencedByTheModel(Relation relation) =>
        !relation.HoldsMany && relation.ToColumn == Model.Instanciate(relation.TargetType).GetPrimaryKey();

    Model BuildRelated(Relation relation, IReadOnlyDictionary<string, object?>? overrides, Database? database)
    {
        // Kept per relation, so its values keep coming from one sequence across MakeMany() and CreateMany()
        if (!relationFactories.TryGetValue(relation.Name, out var factory))
        {
            var relatedSeed = seed is { } value ? SeedOf($"{value}{relation.TargetType.FullName}") : (int?)null;
            relationFactories[relation.Name] = factory = For(relation.TargetType).CopyWith(relatedSeed, relationTree.Children[relation.Name]);
        }

        return database is null ? factory.MakeModel(overrides) : factory.CreateModel(overrides, database);
    }

    static bool IsLeftToTheDatabase(Model prototype, ModelField field) =>
        field.IsAutoIncrement || field.IsGenerated || field.HasDefault && field.Name == prototype.GetPrimaryKey();

    object? FakeReference(ModelField field, Database? database)
    {
        if (database is null || field.ReferenceModel is not { } referencedModel)
            return Faker.Random.Long(1, 1000);

        return For(referencedModel).CreateModel(null, database).Get(field.ReferenceField!);
    }

    object FakeUniqueValue(ModelField field)
    {
        if (!usedUniqueValues.TryGetValue(field.Name, out var used))
            usedUniqueValues[field.Name] = used = [];

        for (var attempt = 0; attempt < UniqueAttempts; attempt++)
        {
            var value = FakeColumnValue(field);
            if (used.Add(value))
                return value;
        }

        throw new InvalidOperationException($"Could not fake a new unique value for [{ModelType.Name}.{field.Name}] after {UniqueAttempts} attempts: give it in Definition()");
    }

    object FakeColumnValue(ModelField field) => field.Type switch
    {
        FieldType.Integer => Faker.Random.Long(1, 1000),
        FieldType.Float => Math.Round(Faker.Random.Double(0, 1000), 2),
        FieldType.Boolean => Faker.Random.Bool(),
        FieldType.Decimal => FakeDecimal(field),
        FieldType.Date => DateOnly.FromDateTime(Faker.Date.Between(EarliestFakeDate, LatestFakeDate)),
        FieldType.Datetime or FieldType.Timestamp => ToWholeSeconds(Faker.Date.Between(EarliestFakeDate, LatestFakeDate)),
        FieldType.Json or FieldType.Jsonb => new Dictionary<string, object?> { [Faker.Lorem.Word()] = Faker.Lorem.Word() },
        _ => Truncate(Faker.Lorem.Sentence(3).TrimEnd('.'), field.Length ?? 50),
    };

    decimal FakeDecimal(ModelField field)
    {
        var scale = field.DecimalScale ?? 2;
        var integerDigits = (field.DecimalDigits ?? 10) - scale;
        var maximum = Math.Min(Math.Pow(10, integerDigits) - 1, 1_000_000);
        return Math.Round((decimal)Faker.Random.Double(0, maximum), scale);
    }

    static DateTime ToWholeSeconds(DateTime moment) =>
        new(moment.Ticks - moment.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);

    static string Truncate(string text, int length) => text.Length <= length ? text : text[..length];
}

public class ModelFactory<TModel> : ModelFactory where TModel : Model<TModel>, IModelDescriptor, new()
{
    public sealed override Type ModelType => typeof(TModel);

    public TModel Make(IReadOnlyDictionary<string, object?>? overrides = null) => (TModel)MakeModel(overrides);

    public TModel Create(IReadOnlyDictionary<string, object?>? overrides = null, Database? database = null) =>
        (TModel)CreateModel(overrides, database ?? Database.Instance);

    public IReadOnlyList<TModel> MakeMany(int count, IReadOnlyDictionary<string, object?>? overrides = null) =>
        [.. Enumerable.Range(0, count).Select(_ => Make(overrides))];

    public IReadOnlyList<TModel> CreateMany(int count, IReadOnlyDictionary<string, object?>? overrides = null, Database? database = null) =>
        [.. Enumerable.Range(0, count).Select(_ => Create(overrides, database))];

    public ModelFactory<TModel> WithSeed(int seed) => (ModelFactory<TModel>)CopyWith(seed, RelationTree);

    public ModelFactory<TModel> With(params IEnumerable<string> relations) => (ModelFactory<TModel>)CopyWith(Seed, RelationTree.From(relations));
}
