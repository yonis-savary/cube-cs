namespace Cube.Data.Models;

public abstract class ModelResource
{
    public abstract Type ModelType { get; }

    internal abstract object OutputOf(Model model);
}

public abstract class ModelResource<TModel> : ModelResource where TModel : Model
{
    public sealed override Type ModelType => typeof(TModel);

    public abstract object ToOutput(TModel model);

    public object Of(TModel model) => ToOutput(model);

    public IReadOnlyList<object> Of(IEnumerable<TModel> models) => [.. models.Select(ToOutput)];

    internal sealed override object OutputOf(Model model) => ToOutput((TModel)model);
}
