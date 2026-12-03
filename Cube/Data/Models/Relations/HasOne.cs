using Cube.Data.Sql;

namespace Cube.Data.Models.Relations;

public sealed class HasOne<TModel> : Relation where TModel : Model<TModel>, IModelDescriptor, new()
{
    internal HasOne(string name, Model owner, string fromColumn, string toColumn) : base(name, owner, fromColumn, typeof(TModel), toColumn)
    {
    }

    public override bool HoldsMany => false;

    public TModel? Value => IsLoaded ? (TModel?)Owner.References[Name] : throw NotLoaded();

    public TModel? Load(Database? database = null)
    {
        var found = OwnerValue is { } value
            ? Model<TModel>.FindWhere(new Dictionary<string, object?> { [ToColumn] = value }, null, database)
            : null;

        Owner.SetReference(Name, found);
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
            if (model.HasField(ToColumn) && OwnerValue is { } value)
                model.Set(ToColumn, value);

            model.SaveModel(database);
        });

        Owner.SetReference(Name, model);
    }
}
