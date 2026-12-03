using Cube.Core;
using Cube.Env;

namespace Cube.Security;

public abstract class UserStorage<TSelf>(Storage storage) : UserComponent<TSelf>, IUserComponent<TSelf>
    where TSelf : UserStorage<TSelf>
{
    public Storage Storage { get; } = storage;

    public static TSelf GetUserInstance(object userId, string userHash)
    {
        var directory = typeof(TSelf).FullName!.Replace('.', '/').ToLowerInvariant();
        return (TSelf)Injector.Instance.Instanciate(typeof(TSelf), Env.Storage.Instance.Child(directory).Child(userHash));
    }
}
