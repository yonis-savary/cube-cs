using Cube.Data.Models;

namespace Cube.Security.Providers;

public interface IVerifiesBearerTokens : IAuthenticationProvider
{
    Model? UserByBearerToken(string token);

    Task<Model?> UserByBearerTokenAsync(string token) => Task.FromResult(UserByBearerToken(token));
}
