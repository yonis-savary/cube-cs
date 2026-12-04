using Cube.Data.Models;

namespace Cube.Security.Providers;

public interface IVerifiesCredentials : IAuthenticationProvider
{
    Model? Attempt(string identifier, string? password = null);

    Task<Model?> AttemptAsync(string identifier, string? password = null) => Task.FromResult(Attempt(identifier, password));
}
