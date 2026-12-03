using Cube.Data.Models;

namespace Cube.Security.Providers;

public interface IVerifiesBearerTokens : IAuthenticationProvider
{
    Model? UserByBearerToken(string token);
}
