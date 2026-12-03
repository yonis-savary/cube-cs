using Cube.Core;

namespace Cube.Security;

public interface IUserComponent<TSelf> where TSelf : Component<TSelf>, IUserComponent<TSelf>
{
    static abstract TSelf GetUserInstance(object userId, string userHash);
}
