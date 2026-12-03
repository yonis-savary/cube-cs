using Cube.Data.Sql;

namespace Cube.Data.Models.Relations;

public sealed class HasMany<TModel> : Relation where TModel : Model<TModel>, IModelDescriptor, new()
{
    internal HasMany(string name, Model owner, string fromColumn, string toColumn) : base(name, owner, fromColumn, typeof(TModel), toColumn)
    {
    }

    public override bool HoldsMany => true;

    public IReadOnlyList<TModel> Values => IsLoaded ? [.. Model.ModelsOf(Owner.References[Name]).Cast<TModel>()] : throw NotLoaded();

    public IReadOnlyList<TModel> Load(Database? database = null)
    {
        IReadOnlyList<TModel> found = OwnerValue is { } value
            ? Model<TModel>.Select().Where(ToColumn, value).Fetch(database)
            : [];

        Owner.SetReference(Name, found.Cast<Model>().ToList());
        return found;
    }

    public TModel Bind(TModel model)
    {
        BindModel(model);
        return model;
    }

    internal override void LoadModels(Database? database) => Load(database);

    internal override void BindModel(Model model)
    {
        Owner.OnSaved(database =>
        {
            model.Set(ToColumn, OwnerValue);
            model.SaveModel(database);
        });

        Owner.PushReference(Name, model);
    }
}
