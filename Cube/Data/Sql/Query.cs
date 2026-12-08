using System.Collections;
using Cube.Core;
using Cube.Data.Models;
using Cube.Data.Models.Relations;
using Cube.Data.Sql.Queries;

namespace Cube.Data.Sql;

public abstract class Query
{
    private protected Query(QueryType type, string table, Type modelType)
    {
        if (!typeof(Model).IsAssignableFrom(modelType))
            throw new ArgumentException($"[{modelType.Name}] cannot be the model of a query: it does not extend Model");

        Base = new QueryBase(type, Identifier.AssertName(table), modelType);
    }

    public QueryBase Base { get; }

    public IReadOnlyList<string> InsertFields { get; private protected set; } = [];

    public List<IReadOnlyList<object?>> InsertValues { get; } = [];

    public List<UpdateField> UpdateFields { get; } = [];

    public List<Field> SelectFields { get; } = [];

    public List<Join> Joins { get; } = [];

    public List<Condition> Conditions { get; private protected set; } = [];

    public List<Order> Orders { get; } = [];

    public Limit? Limit { get; private protected set; }

    public List<RelationResolver> Resolvers { get; } = [];

    public static Query<Row> Select(string table) => new(QueryType.Select, table);

    public static Query<Row> Insert(string table) => new(QueryType.Insert, table);

    public static Query<Row> Update(string table) => new(QueryType.Update, table);

    public static Query<Row> Delete(string table) => new(QueryType.Delete, table);

    public static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    public SqlStatement Build(Database? database = null)
    {
        database ??= Database.Instance;
        return database.Builder.Build(this);
    }

    public long Count(Database? database = null) => SyncPath.Result(CountCore(false, database, default));

    public Task<long> CountAsync(Database? database = null, CancellationToken cancellation = default) => CountCore(true, database, cancellation).AsTask();

    public int Execute(Database? database = null) => SyncPath.Result(ExecuteCore(false, database, default));

    public Task<int> ExecuteAsync(Database? database = null, CancellationToken cancellation = default) => ExecuteCore(true, database, cancellation).AsTask();

    internal async ValueTask<long> CountCore(bool async, Database? database, CancellationToken cancellation)
    {
        database ??= Database.Instance;
        var count = await database.ScalarCore(async, database.Builder.BuildCount(this), cancellation);
        return Convert.ToInt64(count ?? 0L, System.Globalization.CultureInfo.InvariantCulture);
    }

    internal ValueTask<int> ExecuteCore(bool async, Database? database, CancellationToken cancellation)
    {
        if (Base.Type == QueryType.Select)
            throw new InvalidOperationException("Execute() runs a write: a select query is read with Fetch(), First() or ToBunch()");

        database ??= Database.Instance;
        return database.ExecCore(async, Build(database), cancellation);
    }

    internal async ValueTask<List<Model>> FetchModelsCore(bool async, Database database, CancellationToken cancellation)
    {
        AssertSelect("Fetch");

        var (columns, rows) = await database.ReadCore(async, Build(database), cancellation);
        var models = rows.Select(row => Hydrate(columns, row)).ToList();

        foreach (var resolver in Resolvers)
            await resolver.EnrichCore(async, models, database, cancellation);
        foreach (var model in models)
            model.MarkAsOriginal(true);

        return models;
    }

    private protected void AssertSelect(string method)
    {
        if (Base.Type != QueryType.Select)
            throw new InvalidOperationException($"{method}() reads rows, it cannot run on a {Base.Type} query: use Execute() to get the number of rows written");
    }

    private protected string GetFieldTable(string field)
    {
        if (Joins.Count == 0)
            return Base.Table;

        return SelectFields.FirstOrDefault(candidate => candidate.Column == field)?.Table
            ?? throw new InvalidOperationException($"Could not determine a table for field [{field}]: the query joins other tables, give it explicitly");
    }

    private protected static bool IsList(object? value) => value is IEnumerable and not string and not byte[] and not IDictionary;

    Model Hydrate(IReadOnlyList<string> columns, object?[] row)
    {
        var model = Model.Instanciate(Base.ModelType);

        if (SelectFields.Count == 0)
        {
            for (var index = 0; index < columns.Count; index++)
                model.Data[columns[index]] = model.FromStorage(columns[index], row[index]);

            return model.MarkAsPersisted(true);
        }

        for (var index = 0; index < SelectFields.Count; index++)
            HydrateField(model, SelectFields[index], row[index]);

        DropMissingJoins(model);
        return model.MarkAsPersisted(true);
    }

    void HydrateField(Model model, Field field, object? value)
    {
        var alias = field.Alias ?? $"{field.Table}.{field.Column}";
        var separator = alias.IndexOf('.');
        var (scope, column) = separator < 0 ? (Base.Table, alias) : (alias[..separator], alias[(separator + 1)..]);

        var target = model;
        foreach (var relation in scope.Split('&').Skip(1))
            target = target.GetOrCreateReference(relation, field.ModelType ?? typeof(Row));

        target.Data[column] = field.ModelField is { } modelField ? modelField.FromStorage(value) : value;
    }

    // A LEFT JOIN without a matching row only brings NULL columns: the HasOne it hydrated is no row at all
    static void DropMissingJoins(Model model)
    {
        foreach (var (name, reference) in model.References.ToArray())
        {
            if (reference is not Model joined)
                continue;
            if (joined.Data.Values.All(value => value is null))
            {
                model.SetReference(name, null);
                continue;
            }

            DropMissingJoins(joined);
        }
    }

    public sealed class QueryBase(QueryType type, string table, Type modelType)
    {
        public QueryType Type { get; } = type;

        public string Table { get; } = table;

        public Type ModelType { get; } = modelType;
    }
}

public sealed class Query<TModel> : Query where TModel : Model
{
    internal Query(QueryType type, string table, Type? modelType = null) : base(type, table, modelType ?? typeof(TModel))
    {
    }

    public Query<TModel> Where(string field, object? value, string @operator = "=", string? table = null)
    {
        table ??= GetFieldTable(field);
        @operator = Identifier.AssertOperator(@operator);

        if (IsList(value))
        {
            @operator = @operator switch
            {
                "=" => "IN",
                "<>" or "!=" => "NOT IN",
                _ => @operator,
            };

            var isEmpty = !((IEnumerable)value!).Cast<object?>().Any();
            if (isEmpty)
                return WhereRaw(@operator == "NOT IN" ? "1=1" : "1=0");
        }

        if (value is null)
        {
            @operator = @operator switch
            {
                "=" => "IS",
                "<>" or "!=" => "IS NOT",
                _ => @operator,
            };
        }

        Conditions.Add(new FieldCondition(table, field, @operator, value));
        return this;
    }

    public Query<TModel> Where(IReadOnlyDictionary<string, object?> conditions, string? table = null)
    {
        foreach (var (field, value) in conditions)
            Where(field, value, "=", table);

        return this;
    }

    public Query<TModel> WhereIn(string field, object value, string? table = null) => Where(field, value, "IN", table);

    public Query<TModel> WhereNotIn(string field, object value, string? table = null) => Where(field, value, "NOT IN", table);

    public Query<TModel> WhereRaw(string expression, params IReadOnlyList<object?> values)
    {
        Conditions.Add(new RawCondition(expression, values));
        return this;
    }

    public Query<TModel> WhereGroup(Action<Query<TModel>> groupBuilder)
    {
        var parentConditions = Conditions;
        Conditions = [];

        groupBuilder(this);

        parentConditions.Add(new ConditionGroup(Conditions));
        Conditions = parentConditions;
        return this;
    }

    public Query<TModel> Or()
    {
        Conditions.Add(OrSeparator.Instance);
        return this;
    }

    public Query<TModel> When(bool condition, Action<Query<TModel>> callback, Action<Query<TModel>>? elseCallback = null)
    {
        if (condition)
            callback(this);
        else
            elseCallback?.Invoke(this);

        return this;
    }

    public Query<TModel> InsertField(params IEnumerable<string> fields)
    {
        InsertFields = [.. fields.Select(Identifier.AssertColumn)];
        return this;
    }

    public Query<TModel> Values(params IEnumerable<IReadOnlyList<object?>> rows)
    {
        foreach (var row in rows)
        {
            if (row.Count != InsertFields.Count)
                throw new ArgumentException($"An inserted row holds {row.Count} values for {InsertFields.Count} fields ({string.Join(", ", InsertFields)})");

            InsertValues.Add(row);
        }

        return this;
    }

    public Query<TModel> SelectField(string field, string? table = null, string? alias = null, Type? modelType = null, ModelField? modelField = null)
    {
        table ??= GetFieldTable(field);
        SelectFields.Add(new Field(table, field, null, alias, modelType, modelField));
        return this;
    }

    public Query<TModel> SelectExpression(string expression, string? alias = null)
    {
        SelectFields.Add(new Field(expression: expression, alias: alias));
        return this;
    }

    public Query<TModel> Join(string type, string table, string? alias = null, FieldComparison? condition = null)
    {
        Joins.Add(new Join(type, table, alias, condition));
        return this;
    }

    public Query<TModel> WithLimit(int? count = null, int? offset = null)
    {
        Limit = new Limit(count, offset);
        return this;
    }

    public Query<TModel> Limitless()
    {
        Limit = null;
        return this;
    }

    public Query<TModel> Order(string fieldOrAlias, string direction = "DESC", string? table = null)
    {
        table ??= GetFieldTable(fieldOrAlias);
        Orders.Add(new Order(fieldOrAlias, direction, table));
        return this;
    }

    public Query<TModel> Set(string field, object? value, string? table = null)
    {
        table ??= GetFieldTable(field);
        UpdateFields.Add(new UpdateField(table, field, value));
        return this;
    }

    public Query<TModel> Set(IReadOnlyDictionary<string, object?> values, string? table = null)
    {
        foreach (var (field, value) in values)
            Set(field, value, table);

        return this;
    }

    public Query<TModel> With(params IEnumerable<string> relations) => ExploreTree(Base.ModelType, RelationTree.From(relations), Base.Table);

    public Query<TModel> ExploreTree(Type modelType, RelationTree tree, string joinPath)
    {
        var prototype = Model.Instanciate(modelType);

        foreach (var (name, subtree) in tree.Children)
        {
            var relation = prototype.GetRelation(name);
            if (relation.HoldsMany)
            {
                Resolvers.Add(new RelationResolver(relation, [.. joinPath.Split('&').Skip(1)], subtree));
                continue;
            }

            var target = Model.Instanciate(relation.TargetType);
            var relationPath = $"{joinPath}&{name}";

            Join("LEFT", target.GetTable(), relationPath, new FieldComparison(joinPath, relation.FromColumn, "=", relationPath, relation.ToColumn));
            foreach (var field in target.GetFields().Values)
                SelectField(field.Name, relationPath, $"{relationPath}.{field.Name}", relation.TargetType, field);

            ExploreTree(relation.TargetType, subtree, relationPath);
        }

        return this;
    }

    public bool Exists(Database? database = null) => Copy().WithLimit(1).Count(database) > 0;

    public async Task<bool> ExistsAsync(Database? database = null, CancellationToken cancellation = default) =>
        await Copy().WithLimit(1).CountAsync(database, cancellation) > 0;

    public IReadOnlyList<TModel> Fetch(Database? database = null) => SyncPath.Result(FetchCore(false, database, default));

    public Task<IReadOnlyList<TModel>> FetchAsync(Database? database = null, CancellationToken cancellation = default) =>
        FetchCore(true, database, cancellation).AsTask();

    public Bunch<TModel> ToBunch(Database? database = null) => Bunch.Wrap(Fetch(database));

    public async Task<Bunch<TModel>> ToBunchAsync(Database? database = null, CancellationToken cancellation = default) =>
        Bunch.Wrap(await FetchAsync(database, cancellation));

    public TModel? First(Database? database = null) => SyncPath.Result(FirstCore(false, database, default));

    public Task<TModel?> FirstAsync(Database? database = null, CancellationToken cancellation = default) => FirstCore(true, database, cancellation).AsTask();

    public void Chunk(int size, Action<IReadOnlyList<TModel>> callback, Database? database = null)
    {
        AssertSelect(nameof(Chunk));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        database ??= Database.Instance;

        var count = Limitless().Count(database);
        for (var offset = 0; offset < count; offset += size)
            callback(WithLimit(size, offset).Fetch(database));
    }

    public async Task ChunkAsync(int size, Func<IReadOnlyList<TModel>, Task> callback, Database? database = null, CancellationToken cancellation = default)
    {
        AssertSelect(nameof(Chunk));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        database ??= Database.Instance;

        var count = await Limitless().CountAsync(database, cancellation);
        for (var offset = 0; offset < count; offset += size)
            await callback(await WithLimit(size, offset).FetchAsync(database, cancellation));
    }

    internal async ValueTask<IReadOnlyList<TModel>> FetchCore(bool async, Database? database, CancellationToken cancellation)
    {
        database ??= Database.Instance;
        return [.. (await FetchModelsCore(async, database, cancellation)).Cast<TModel>()];
    }

    async ValueTask<TModel?> FirstCore(bool async, Database? database, CancellationToken cancellation)
    {
        AssertSelect(nameof(First));
        return (await WithLimit(1).FetchCore(async, database, cancellation)).FirstOrDefault();
    }

    Query<TModel> Copy()
    {
        var copy = new Query<TModel>(Base.Type, Base.Table, Base.ModelType)
        {
            InsertFields = InsertFields,
            Conditions = [.. Conditions],
            Limit = Limit,
        };

        copy.InsertValues.AddRange(InsertValues);
        copy.UpdateFields.AddRange(UpdateFields);
        copy.SelectFields.AddRange(SelectFields);
        copy.Joins.AddRange(Joins);
        copy.Orders.AddRange(Orders);
        copy.Resolvers.AddRange(Resolvers);
        return copy;
    }
}
