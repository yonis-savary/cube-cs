using Cube.Env.Configuration;
using Cube.IntegrationApp.Models;
using Cube.Queues;
using Cube.Queues.Drivers;
using Cube.Security;
using Cube.Security.Providers;

namespace Cube.IntegrationApp.Configuration;

public sealed class AppConfiguration : ConfigurationSource
{
    public override IEnumerable<ConfigurationElement> GetElements()
    {
        yield return new AuthenticationConfiguration(new PasswordAuthentication(typeof(Customer), ["email"], "password"));
        yield return new QueueConfiguration(new DatabaseQueueDriver());
    }
}
