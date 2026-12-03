using Cube.Data.Models;

namespace Cube.Security.Providers;

public class ModelAuthentication : IAuthenticationProvider
{
    public ModelAuthentication(Type model)
    {
        if (!typeof(Model).IsAssignableFrom(model) || model.IsAbstract)
            throw new ArgumentException($"[{model.FullName}] cannot authenticate users: it is not a concrete class extending [{typeof(Model).FullName}]", nameof(model));

        ModelType = model;
    }

    public Type ModelType { get; }

    public virtual IReadOnlyList<string> CredentialFields => [];

    public virtual Model? UserById(object id) => Model.FindByKey(ModelType, id);
}
