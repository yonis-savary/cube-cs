using Cube.Core;
using Cube.Data.Sql;

namespace Cube.Data.Models.Relations;

public sealed class HasOne<TModel> : Relation where TModel : Model<TModel>, IModelDescriptor, new()
{
    internal HasOne(string name, Model owner, string fromColumn, string toColumn) : base(name, owner, fromColumn, typeof(TModel), toColumn)
    {
    }

    public override bool HoldsMany => false;

    public TModel? Value => IsLoaded ? (TModel?)Owner.References[Name] : throw NotLoaded();

    public TModel? Load(Database? database = null) => SyncPath.Result(LoadCore(false, database, default));

    public Task<TModel?> LoadAsync(Database? database = null, CancellationToken cancellation = default) => LoadCore(true, database, cancellation).AsTask();

    public TModel Bind(TModel model)
    {
        BindModel(model);
        return model;
    }

    internal override async ValueTask LoadModelsCore(bool async, Database? database, CancellationToken cancellation) =>
        await LoadCore(async, database, cancellation);

    internal override void BindModel(Model model)
    {
        Owner.OnSavedCore((database, async, cancellation) =>
        {
            if (model.HasField(ToColumn) && OwnerValue is { } value)
                model.Set(ToColumn, value);

            return model.SaveModelCore(async, database, cancellation);
        });

        Owner.SetReference(Name, model);
    }

    async ValueTask<TModel?> LoadCore(bool async, Database? database, CancellationToken cancellation)
    {
        var found = OwnerValue is { } value
            ? (TModel?)await Model.FindWhereCore(async, typeof(TModel), new Dictionary<string, object?> { [ToColumn] = value }, [], database, cancellation)
            : null;

        Owner.SetReference(Name, found);
        return found;
    }
}
