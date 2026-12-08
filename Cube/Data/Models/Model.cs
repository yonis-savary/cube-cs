using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using Cube.Core;
using Cube.Data.Models.Relations;
using Cube.Data.Sql;
using Cube.Data.Sql.Queries;
using Cube.Web.Http;
using Cube.Web.Http.Rules;

namespace Cube.Data.Models;

public abstract class Model
{
    static readonly ConcurrentDictionary<Type, IReadOnlyDictionary<string, PropertyInfo>> RelationProperties = new();

    readonly Dictionary<string, object?> references = [];
    readonly List<Func<Database, bool, CancellationToken, ValueTask>> savedCallbacks = [];

    public Dictionary<string, object?> Data { get; private set; } = [];

    public IReadOnlyDictionary<string, object?> Original { get; private set; } = new Dictionary<string, object?>();

    public IReadOnlyDictionary<string, object?> References => references;

    public bool IsPersisted { get; private set; }

    public abstract string GetTable();

    public abstract string? GetPrimaryKey();

    public abstract IReadOnlyDictionary<string, ModelField> GetFields();

    protected virtual bool AllowsAnyField => false;

    public bool HasField(string field) => GetFields().ContainsKey(field);

    public object? GetId() => GetPrimaryKey() is { } primaryKey ? Data.GetValueOrDefault(primaryKey) : null;

    public object? Get(string field)
    {
        if (Data.TryGetValue(field, out var value))
            return value;
        if (HasField(field) || AllowsAnyField)
            return null;

        throw new ArgumentException($"[{GetType().Name}] has no [{field}] field");
    }

    public T Get<T>(string field) => Get(field) switch
    {
        null => default!,
        T typed => typed,
        var other => (T)Convert.ChangeType(other, System.Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T), CultureInfo.InvariantCulture),
    };

    public void Set(string field, object? value)
    {
        if (GetFields().TryGetValue(field, out var modelField))
        {
            Data[field] = modelField.Parse(value);
            return;
        }
        if (!AllowsAnyField)
            throw new ArgumentException($"[{GetType().Name}] has no [{field}] field, use Merge() to ignore the keys a model does not hold");

        Data[field] = value;
    }

    public void OnSaved(Action<Database> callback) => savedCallbacks.Add((database, _, _) =>
    {
        callback(database);
        return ValueTask.CompletedTask;
    });

    public IEnumerable<Relation> GetRelations() => RelationPropertiesOf(GetType()).Values.Select(property => (Relation)property.GetValue(this)!);

    public Relation GetRelation(string name) =>
        FindRelation(name)
            ?? throw new ArgumentException($"[{GetType().Name}] has no relation [{name}], it has: {string.Join(", ", RelationPropertiesOf(GetType()).Keys)}");

    public bool IsLoaded(string relation) => IsTreeLoaded(RelationTree.From([relation]));

    public void Destroy(Database? database = null) => SyncPath.Wait(DestroyCore(false, database, default));

    public Task DestroyAsync(Database? database = null, CancellationToken cancellation = default) => DestroyCore(true, database, cancellation).AsTask();

    public void Reload(Database? database = null) => SyncPath.Wait(ReloadCore(false, database, default));

    public Task ReloadAsync(Database? database = null, CancellationToken cancellation = default) => ReloadCore(true, database, cancellation).AsTask();

    public Dictionary<string, object?> DataToDictionary()
    {
        var fields = GetFields();
        return Data.ToDictionary(entry => entry.Key, entry => fields.TryGetValue(entry.Key, out var field) ? field.ToOutput(entry.Value) : entry.Value);
    }

    public Dictionary<string, object?> ToDictionary()
    {
        var output = DataToDictionary();
        foreach (var (name, reference) in references)
        {
            output[name] = reference switch
            {
                Model model => model.ToDictionary(),
                IEnumerable<Model> models => models.Select(model => model.ToDictionary()).ToList(),
                _ => null,
            };
        }

        return output;
    }

    internal static Model Instanciate(Type modelType) => (Model)Activator.CreateInstance(modelType)!;

    internal static Query<TModel> SelectQuery<TModel>(Model prototype) where TModel : Model
    {
        var table = prototype.GetTable();
        var query = new Query<TModel>(QueryType.Select, table, prototype.GetType());

        foreach (var field in prototype.GetFields().Values)
            query.SelectField(field.Name, table, null, prototype.GetType(), field);

        return query;
    }

    internal static Model? FindWhere(Type modelType, IReadOnlyDictionary<string, object?> conditions, IEnumerable<string> with, Database? database) =>
        SyncPath.Result(FindWhereCore(false, modelType, conditions, with, database, default));

    internal static async ValueTask<Model?> FindWhereCore(bool async, Type modelType, IReadOnlyDictionary<string, object?> conditions, IEnumerable<string> with, Database? database, CancellationToken cancellation)
    {
        var prototype = Instanciate(modelType);
        var found = await SelectQuery<Model>(prototype)
            .With(with)
            .Where(conditions, prototype.GetTable())
            .WithLimit(1)
            .FetchCore(async, database, cancellation);

        return found.FirstOrDefault();
    }

    internal static Model? FindByKey(Type modelType, object? key, Database? database = null) =>
        SyncPath.Result(FindByKeyCore(false, modelType, key, database, default));

    internal static ValueTask<Model?> FindByKeyCore(bool async, Type modelType, object? key, Database? database, CancellationToken cancellation)
    {
        var prototype = Instanciate(modelType);
        var primaryKey = prototype.AssertPrimaryKey(nameof(FindByKey));
        return FindWhereCore(async, modelType, new Dictionary<string, object?> { [primaryKey] = prototype.GetFields()[primaryKey].Parse(key) }, [], database, cancellation);
    }

    internal static ObjectParam ToObjectParam(Type modelType, bool nullable, IEnumerable<string> relations, bool nested = false)
    {
        var prototype = Instanciate(modelType);
        var rules = new Dictionary<string, Rule>();

        foreach (var field in prototype.GetFields().Values)
        {
            if (field.IsAutoIncrement)
                continue;

            var forceNullable = field.HasReference && nested;
            var rule = field.ToRule(forceNullable ? true : null);
            rule.IsOptional = field.IsNullable || field.HasDefault || forceNullable;
            rules[field.Name] = rule;
        }

        var relationsByName = prototype.GetRelations().ToDictionary(relation => relation.Name);
        foreach (var name in relations)
        {
            if (!relationsByName.TryGetValue(name, out var relation))
                throw new ArgumentException($"[{modelType.Name}] has no relation [{name}]: expected one of [{string.Join(", ", relationsByName.Keys)}]");

            var targetRule = ToObjectParam(relation.TargetType, true, [], true).WithOptionalKeys(relation.ToColumn);
            rules[relation.Name] = relation.HoldsMany ? Param.Array(targetRule, true).Optional() : targetRule.Optional();
        }

        return Param.Object(rules, nullable)
            .WithTransformer(data => data is IReadOnlyDictionary<string, object?> values ? Instanciate(modelType).Fill(values) : null);
    }

    internal static Model FromRequest(Type modelType, Request request, IReadOnlyDictionary<string, object?>? forced, bool forbidsPrimaryKey, IEnumerable<string>? forbidden, IEnumerable<string>? relations)
    {
        var prototype = Instanciate(modelType);
        var rule = ToObjectParam(modelType, false, relations ?? []);
        if (forbidsPrimaryKey && prototype.GetPrimaryKey() is { } primaryKey)
            rule.Without(primaryKey);
        foreach (var path in forbidden ?? [])
            Forbid(rule, path);

        var validation = rule.Validate(request.All());
        if (!validation.IsValid || validation.Result is not Model model)
            throw new InvalidOperationException($"Could not build a [{modelType.Name}] out of the given request: validate it before calling FromRequest()");

        foreach (var (field, value) in forced ?? new Dictionary<string, object?>())
            model.Set(field, value);

        return model;
    }

    static void Forbid(ObjectParam rule, string path)
    {
        if (path.Split('.', 2) is not [var key, var rest])
        {
            rule.Without(path);
            return;
        }

        var nested = rule.Rules.GetValueOrDefault(key) switch
        {
            ObjectParam objectRule => objectRule,
            ArrayParam { ChildRule: ObjectParam objectRule } => objectRule,
            _ => null,
        };
        if (nested is not null)
            Forbid(nested, rest);
    }

    internal Model MarkAsPersisted(bool relationsToo = false)
    {
        IsPersisted = true;
        foreach (var model in relationsToo ? ReferencedModels() : [])
            model.MarkAsPersisted(true);

        return this;
    }

    internal Model MarkAsOriginal(bool relationsToo = false)
    {
        Original = new Dictionary<string, object?>(Data);
        foreach (var model in relationsToo ? ReferencedModels() : [])
            model.MarkAsOriginal(true);

        return this;
    }

    internal object? FromStorage(string column, object? value) =>
        GetFields().TryGetValue(column, out var field) ? field.FromStorage(value) : value;

    internal Model GetOrCreateReference(string name, Type modelType)
    {
        if (references.GetValueOrDefault(name) is Model existing)
            return existing;

        var created = Instanciate(modelType);
        references[name] = created;
        return created;
    }

    internal void SetReference(string name, object? reference) => references[name] = reference;

    internal void PushReference(string name, Model model)
    {
        if (references.GetValueOrDefault(name) is not List<Model> models)
            references[name] = models = [];

        models.Add(model);
    }

    internal Model Fill(IReadOnlyDictionary<string, object?> values)
    {
        foreach (var (name, value) in values)
        {
            if (HasField(name))
                Set(name, value);
            else if (FindRelation(name) is { } relation)
                BindAll(relation, value);
        }

        MarkAsOriginal();
        return this;
    }

    internal void SaveModel(Database? database) => SyncPath.Wait(SaveModelCore(false, database, default));

    internal void OnSavedCore(Func<Database, bool, CancellationToken, ValueTask> callback) => savedCallbacks.Add(callback);

    internal async ValueTask SaveModelCore(bool async, Database? database, CancellationToken cancellation)
    {
        database ??= Database.Instance;

        var saved = IsPersisted ? await SaveExisting(async, database, cancellation) : await SaveNew(async, database, cancellation);
        if (!saved)
            return;

        foreach (var callback in savedCallbacks.ToArray())
            await callback(database, async, cancellation);
    }

    internal async ValueTask LoadTreeCore(bool async, RelationTree tree, bool skipLoaded, Database? database, CancellationToken cancellation)
    {
        foreach (var (name, subtree) in tree.Children)
        {
            var relation = GetRelation(name);
            if (!skipLoaded || !references.ContainsKey(name))
                await relation.LoadModelsCore(async, database, cancellation);

            foreach (var child in ModelsOf(references.GetValueOrDefault(name)))
                await child.LoadTreeCore(async, subtree, skipLoaded, database, cancellation);
        }
    }

    async ValueTask DestroyCore(bool async, Database? database, CancellationToken cancellation)
    {
        if (!IsPersisted)
            return;

        var conditions = GetPrimaryKey() is { } primaryKey
            ? new Dictionary<string, object?> { [primaryKey] = Original.GetValueOrDefault(primaryKey) }
            : Original;

        await new Query<Model>(QueryType.Delete, GetTable(), GetType())
            .Where(conditions)
            .WithLimit(1)
            .ExecuteCore(async, database, cancellation);

        IsPersisted = false;
    }

    async ValueTask ReloadCore(bool async, Database? database, CancellationToken cancellation)
    {
        if (GetPrimaryKey() is not { } primaryKey)
            return;

        var found = await FindWhereCore(async, GetType(), new Dictionary<string, object?> { [primaryKey] = GetId() }, [], database, cancellation)
            ?? throw new InvalidOperationException($"Cannot reload [{GetType().Name}]: no row has [{primaryKey}] = [{GetId()}]");

        Data = new Dictionary<string, object?>(found.Data);
        MarkAsOriginal();
        IsPersisted = true;

        foreach (var model in ReferencedModels().Where(model => model.IsPersisted).ToList())
            await model.ReloadCore(async, database, cancellation);
    }

    internal void MergeFields(IReadOnlyDictionary<string, object?> values)
    {
        foreach (var (name, value) in values)
        {
            if (HasField(name))
                Set(name, value);
        }
    }

    internal Model ReplicateModel()
    {
        var copy = Instanciate(GetType());
        copy.Data = new Dictionary<string, object?>(Data);

        foreach (var (name, reference) in references)
        {
            if (copy.FindRelation(name) is not { } relation)
                continue;

            foreach (var model in ModelsOf(reference))
                relation.BindModel(model.ReplicateModel());
        }

        return copy.AnonymizeModel();
    }

    internal Model AnonymizeModel()
    {
        if (GetPrimaryKey() is { } primaryKey)
            Data.Remove(primaryKey);

        foreach (var model in ReferencedModels())
            model.AnonymizeModel();

        return this;
    }

    internal string AssertPrimaryKey(string method) =>
        GetPrimaryKey() ?? throw new InvalidOperationException($"{method}() needs a primary key, and [{GetType().Name}] declares none");

    internal static IEnumerable<Model> ModelsOf(object? reference) => reference switch
    {
        Model model => [model],
        IEnumerable<Model> models => models,
        _ => [],
    };

    IEnumerable<Model> ReferencedModels() => references.Values.SelectMany(ModelsOf);

    Relation? FindRelation(string name) =>
        RelationPropertiesOf(GetType()).TryGetValue(name, out var property) ? (Relation)property.GetValue(this)! : null;

    void BindAll(Relation relation, object? value)
    {
        IEnumerable<object?> values = value is IEnumerable<object?> list && relation.HoldsMany ? list : [value];

        foreach (var item in values)
        {
            var model = item switch
            {
                Model given => given,
                IReadOnlyDictionary<string, object?> data => Instanciate(relation.TargetType).Fill(data),
                _ => null,
            };

            if (model is not null)
                relation.BindModel(model);
        }
    }

    bool IsTreeLoaded(RelationTree tree) =>
        tree.Children.All(child => references.ContainsKey(child.Key) && ModelsOf(references[child.Key]).All(model => model.IsTreeLoaded(child.Value)));

    async ValueTask<bool> SaveExisting(bool async, Database database, CancellationToken cancellation)
    {
        var fields = GetFields();
        var patch = new Dictionary<string, object?>();

        foreach (var (name, value) in Data)
        {
            var field = fields.GetValueOrDefault(name);
            if (field?.IsGenerated == true)
                continue;
            if (Original.TryGetValue(name, out var original) && Equals(original, value))
                continue;

            patch[name] = field is null ? value : field.Format(value);
        }

        if (patch.Count > 0)
        {
            var primaryKey = AssertPrimaryKey("Save");
            await new Query<Model>(QueryType.Update, GetTable(), GetType())
                .Where(primaryKey, Original.GetValueOrDefault(primaryKey))
                .Set(patch)
                .ExecuteCore(async, database, cancellation);
        }

        MarkAsOriginal();
        return true;
    }

    async ValueTask<bool> SaveNew(bool async, Database database, CancellationToken cancellation)
    {
        var values = GetFields().Values
            .Where(field => !field.IsGenerated && Data.GetValueOrDefault(field.Name) is not null)
            .ToDictionary(field => field.Name, field => field.Format(Data[field.Name]));

        if (values.Count == 0)
            return false;

        var insert = new Query<Model>(QueryType.Insert, GetTable(), GetType())
            .InsertField(values.Keys)
            .Values([.. values.Values]);
        IsPersisted = true;

        if (GetPrimaryKey() is not { } primaryKey)
        {
            await insert.ExecuteCore(async, database, cancellation);
            MarkAsOriginal();
            return true;
        }

        if (values.ContainsKey(primaryKey))
            await insert.ExecuteCore(async, database, cancellation);
        else
            Data[primaryKey] = GetFields()[primaryKey].Parse(await database.InsertCore(async, insert.Build(database), primaryKey, cancellation));

        await ReloadCore(async, database, cancellation);
        return true;
    }

    static IReadOnlyDictionary<string, PropertyInfo> RelationPropertiesOf(Type modelType) =>
        RelationProperties.GetOrAdd(modelType, type =>
        {
            var prototype = Instanciate(type);
            return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => typeof(Relation).IsAssignableFrom(property.PropertyType) && property.GetIndexParameters().Length == 0)
                .ToDictionary(property => ((Relation)property.GetValue(prototype)!).Name);
        });
}

public abstract class Model<TSelf> : Model where TSelf : Model<TSelf>, IModelDescriptor, new()
{
    public sealed override string GetTable() => TSelf.Table;

    public sealed override string? GetPrimaryKey() => TSelf.PrimaryKey;

    public sealed override IReadOnlyDictionary<string, ModelField> GetFields() => TSelf.Fields;

    public static ModelFactory<TSelf> Factory() => (ModelFactory<TSelf>)ModelFactory.For(typeof(TSelf));

    public static Query<TSelf> Select(params IEnumerable<string> with) => SelectQuery<TSelf>(new TSelf()).With(with);

    public static Query<TSelf> Insert() => new(QueryType.Insert, TSelf.Table);

    public static Query<TSelf> Update() => new(QueryType.Update, TSelf.Table);

    public static Query<TSelf> Delete() => new(QueryType.Delete, TSelf.Table);

    public static TSelf? Find(object? id, IEnumerable<string>? with = null, Database? database = null) =>
        SyncPath.Result(FindCore(false, id, with, database, default));

    public static Task<TSelf?> FindAsync(object? id, IEnumerable<string>? with = null, Database? database = null, CancellationToken cancellation = default) =>
        FindCore(true, id, with, database, cancellation).AsTask();

    public static TSelf? FindWhere(IReadOnlyDictionary<string, object?> conditions, IEnumerable<string>? with = null, Database? database = null) =>
        (TSelf?)FindWhere(typeof(TSelf), conditions, with ?? [], database);

    public static async Task<TSelf?> FindWhereAsync(IReadOnlyDictionary<string, object?> conditions, IEnumerable<string>? with = null, Database? database = null, CancellationToken cancellation = default) =>
        (TSelf?)await FindWhereCore(true, typeof(TSelf), conditions, with ?? [], database, cancellation);

    public static bool Exists(object? id, Database? database = null) => Find(id, null, database) is not null;

    public static async Task<bool> ExistsAsync(object? id, Database? database = null, CancellationToken cancellation = default) =>
        await FindAsync(id, null, database, cancellation) is not null;

    public static bool ExistsWhere(IReadOnlyDictionary<string, object?> conditions, Database? database = null) =>
        FindWhere(conditions, null, database) is not null;

    public static async Task<bool> ExistsWhereAsync(IReadOnlyDictionary<string, object?> conditions, Database? database = null, CancellationToken cancellation = default) =>
        await FindWhereAsync(conditions, null, database, cancellation) is not null;

    public static TSelf FindOrCreate(IReadOnlyDictionary<string, object?> conditions, IReadOnlyDictionary<string, object?>? extras = null, IEnumerable<string>? with = null, Database? database = null) =>
        FindOrCreate(conditions, out _, extras, with, database);

    public static TSelf FindOrCreate(IReadOnlyDictionary<string, object?> conditions, out bool created, IReadOnlyDictionary<string, object?>? extras = null, IEnumerable<string>? with = null, Database? database = null)
    {
        (var model, created) = SyncPath.Result(FindOrCreateCore(false, conditions, extras, with, database, default));
        return model;
    }

    /// <summary>The model found or inserted, and whether it was inserted.</summary>
    public static Task<(TSelf Model, bool Created)> FindOrCreateAsync(IReadOnlyDictionary<string, object?> conditions, IReadOnlyDictionary<string, object?>? extras = null, IEnumerable<string>? with = null, Database? database = null, CancellationToken cancellation = default) =>
        FindOrCreateCore(true, conditions, extras, with, database, cancellation).AsTask();

    public static TSelf? Last(string? key = null, Database? database = null)
    {
        key ??= new TSelf().AssertPrimaryKey(nameof(Last));
        return Select().Order(key, "DESC").First(database);
    }

    public static Task<TSelf?> LastAsync(string? key = null, Database? database = null, CancellationToken cancellation = default)
    {
        key ??= new TSelf().AssertPrimaryKey(nameof(Last));
        return Select().Order(key, "DESC").FirstAsync(database, cancellation);
    }

    public static TSelf InsertRow(IReadOnlyDictionary<string, object?> data, Database? database = null) => FromDictionary(data).Save(database);

    public static Task<TSelf> InsertRowAsync(IReadOnlyDictionary<string, object?> data, Database? database = null, CancellationToken cancellation = default) =>
        FromDictionary(data).SaveAsync(database, cancellation);

    public static TSelf? UpdateRow(object? id, IReadOnlyDictionary<string, object?> data, Database? database = null) =>
        SyncPath.Result(UpdateRowCore(false, id, data, database, default));

    public static Task<TSelf?> UpdateRowAsync(object? id, IReadOnlyDictionary<string, object?> data, Database? database = null, CancellationToken cancellation = default) =>
        UpdateRowCore(true, id, data, database, cancellation).AsTask();

    public static TSelf? DeleteId(object? id, Database? database = null)
    {
        var found = Find(id, null, database);
        found?.Destroy(database);
        return found;
    }

    public static async Task<TSelf?> DeleteIdAsync(object? id, Database? database = null, CancellationToken cancellation = default)
    {
        var found = await FindAsync(id, null, database, cancellation);
        if (found is not null)
            await found.DestroyAsync(database, cancellation);

        return found;
    }

    public static IReadOnlyList<TSelf> DeleteWhere(IReadOnlyDictionary<string, object?> conditions, Database? database = null)
    {
        var deleted = Select().Where(conditions).Fetch(database);
        Delete().Where(conditions).Execute(database);
        return deleted;
    }

    public static async Task<IReadOnlyList<TSelf>> DeleteWhereAsync(IReadOnlyDictionary<string, object?> conditions, Database? database = null, CancellationToken cancellation = default)
    {
        var deleted = await Select().Where(conditions).FetchAsync(database, cancellation);
        await Delete().Where(conditions).ExecuteAsync(database, cancellation);
        return deleted;
    }

    public static TSelf FromDictionary(IReadOnlyDictionary<string, object?> data) => (TSelf)new TSelf().Fill(data);

    public static ObjectParam ToObjectParam(bool nullable = false, IEnumerable<string>? relations = null) => ToObjectParam(typeof(TSelf), nullable, relations ?? []);

    public static TSelf FromRequest(Request request, IReadOnlyDictionary<string, object?>? forced = null, bool forbidsPrimaryKey = true, IEnumerable<string>? forbidden = null, IEnumerable<string>? relations = null) =>
        (TSelf)FromRequest(typeof(TSelf), request, forced, forbidsPrimaryKey, forbidden, relations);

    public TSelf Save(Database? database = null)
    {
        SyncPath.Wait(SaveModelCore(false, database, default));
        return (TSelf)this;
    }

    public async Task<TSelf> SaveAsync(Database? database = null, CancellationToken cancellation = default)
    {
        await SaveModelCore(true, database, cancellation);
        return (TSelf)this;
    }

    public TSelf Patch(IReadOnlyDictionary<string, object?> data, Database? database = null)
    {
        foreach (var (field, value) in data)
            Set(field, value);

        return Save(database);
    }

    public Task<TSelf> PatchAsync(IReadOnlyDictionary<string, object?> data, Database? database = null, CancellationToken cancellation = default)
    {
        foreach (var (field, value) in data)
            Set(field, value);

        return SaveAsync(database, cancellation);
    }

    public TSelf Merge(IReadOnlyDictionary<string, object?> data)
    {
        MergeFields(data);
        return (TSelf)this;
    }

    public TSelf Merge(Request request) =>
        request.Validated() is IReadOnlyDictionary<string, object?> validated
            ? Merge(validated)
            : throw new ArgumentException($"[{request.GetType().Name}] does not validate an object, it cannot be merged into [{typeof(TSelf).Name}]");

    public TSelf Load(params IEnumerable<string> relations) => Load(relations, null);

    public TSelf Load(IEnumerable<string> relations, Database? database)
    {
        SyncPath.Wait(LoadTreeCore(false, RelationTree.From(relations), false, database, default));
        return (TSelf)this;
    }

    public async Task<TSelf> LoadAsync(IEnumerable<string> relations, Database? database = null, CancellationToken cancellation = default)
    {
        await LoadTreeCore(true, RelationTree.From(relations), false, database, cancellation);
        return (TSelf)this;
    }

    public TSelf LoadMissing(params IEnumerable<string> relations) => LoadMissing(relations, null);

    public TSelf LoadMissing(IEnumerable<string> relations, Database? database)
    {
        SyncPath.Wait(LoadTreeCore(false, RelationTree.From(relations), true, database, default));
        return (TSelf)this;
    }

    public async Task<TSelf> LoadMissingAsync(IEnumerable<string> relations, Database? database = null, CancellationToken cancellation = default)
    {
        await LoadTreeCore(true, RelationTree.From(relations), true, database, cancellation);
        return (TSelf)this;
    }

    public TSelf Replicate() => (TSelf)ReplicateModel();

    public TSelf Anonymize() => (TSelf)AnonymizeModel();

    static async ValueTask<TSelf?> FindCore(bool async, object? id, IEnumerable<string>? with, Database? database, CancellationToken cancellation)
    {
        var primaryKey = new TSelf().AssertPrimaryKey(nameof(Find));
        return (TSelf?)await FindWhereCore(async, typeof(TSelf), new Dictionary<string, object?> { [primaryKey] = id }, with ?? [], database, cancellation);
    }

    static async ValueTask<(TSelf Model, bool Created)> FindOrCreateCore(bool async, IReadOnlyDictionary<string, object?> conditions, IReadOnlyDictionary<string, object?>? extras, IEnumerable<string>? with, Database? database, CancellationToken cancellation)
    {
        extras ??= new Dictionary<string, object?>();
        var found = (TSelf?)await FindWhereCore(async, typeof(TSelf), conditions, with ?? [], database, cancellation);
        if (found is null)
        {
            var data = new Dictionary<string, object?>(conditions);
            foreach (var (field, value) in extras)
                data[field] = value;

            var inserted = FromDictionary(data);
            await inserted.SaveModelCore(async, database, cancellation);
            return (inserted, true);
        }

        foreach (var (field, value) in extras)
            found.Set(field, value);

        await found.SaveModelCore(async, database, cancellation);
        return (found, false);
    }

    static async ValueTask<TSelf?> UpdateRowCore(bool async, object? id, IReadOnlyDictionary<string, object?> data, Database? database, CancellationToken cancellation)
    {
        var primaryKey = new TSelf().AssertPrimaryKey(nameof(UpdateRow));
        var known = data.Where(entry => TSelf.Fields.ContainsKey(entry.Key)).ToDictionary();

        await Update().Where(primaryKey, id).Set(known).ExecuteCore(async, database, cancellation);
        return await FindCore(async, id, null, database, cancellation);
    }

    protected HasOne<TOther> HasOne<TOther>(string name, string fromColumn, string toColumn) where TOther : Model<TOther>, IModelDescriptor, new() =>
        new(name, this, fromColumn, toColumn);

    protected HasMany<TOther> HasMany<TOther>(string name, string fromColumn, string toColumn) where TOther : Model<TOther>, IModelDescriptor, new() =>
        new(name, this, fromColumn, toColumn);
}
