using Cube.Core;
using Cube.Data.Sql;

namespace Cube.Data.Models.Relations;

public sealed class HasMany<TModel> : Relation where TModel : Model<TModel>, IModelDescriptor, new()
{
    internal HasMany(string name, Model owner, string fromColumn, string toColumn) : base(name, owner, fromColumn, typeof(TModel), toColumn)
    {
    }

    public override bool HoldsMany => true;

    public IReadOnlyList<TModel> Values => IsLoaded ? [.. Model.ModelsOf(Owner.References[Name]).Cast<TModel>()] : throw NotLoaded();

    public IReadOnlyList<TModel> Load(Database? database = null) => SyncPath.Result(LoadCore(false, database, default));

    public Task<IReadOnlyList<TModel>> LoadAsync(Database? database = null, CancellationToken cancellation = default) =>
        LoadCore(true, database, cancellation).AsTask();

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
            model.Set(ToColumn, OwnerValue);
            return model.SaveModelCore(async, database, cancellation);
        });

        Owner.PushReference(Name, model);
    }

    async ValueTask<IReadOnlyList<TModel>> LoadCore(bool async, Database? database, CancellationToken cancellation)
    {
        IReadOnlyList<TModel> found = OwnerValue is { } value
            ? await Model<TModel>.Select().Where(ToColumn, value).FetchCore(async, database, cancellation)
            : [];

        Owner.SetReference(Name, found.Cast<Model>().ToList());
        return found;
    }
}
