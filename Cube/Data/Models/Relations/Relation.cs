using Cube.Data.Sql;
using Cube.Data.Sql.Queries;

namespace Cube.Data.Models.Relations;

public abstract class Relation
{
    private protected Relation(string name, Model owner, string fromColumn, Type targetType, string toColumn)
    {
        Name = name;
        Owner = owner;
        FromColumn = Identifier.AssertColumn(fromColumn);
        TargetType = targetType;
        ToColumn = Identifier.AssertColumn(toColumn);
    }

    public string Name { get; }

    public Model Owner { get; }

    public string FromColumn { get; }

    public Type TargetType { get; }

    public string ToColumn { get; }

    public abstract bool HoldsMany { get; }

    public bool IsLoaded => Owner.References.ContainsKey(Name);

    private protected object? OwnerValue => Owner.Data.GetValueOrDefault(FromColumn);

    private protected InvalidOperationException NotLoaded() =>
        new($"Relation [{Name}] of [{Owner.GetType().Name}] is not loaded: call Load() on it, or select it With(\"{Name}\")");

    internal abstract ValueTask LoadModelsCore(bool async, Database? database, CancellationToken cancellation);

    internal abstract void BindModel(Model model);
}
