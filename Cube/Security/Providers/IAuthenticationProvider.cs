using Cube.Data.Models;

namespace Cube.Security.Providers;

public interface IAuthenticationProvider
{
    IReadOnlyList<string> CredentialFields { get; }

    Model? UserById(object id);

    Task<Model?> UserByIdAsync(object id) => Task.FromResult(UserById(id));
}
