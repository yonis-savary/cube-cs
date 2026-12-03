using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Cube.Core;

namespace Cube.Security;

public abstract class UserComponent<TSelf> : Component<TSelf>, IHasDefaultInstance<TSelf>
    where TSelf : UserComponent<TSelf>, IUserComponent<TSelf>
{
    public static TSelf GetDefaultInstance()
    {
        var userId = Authentication.Instance.UserId()
            ?? throw new InvalidOperationException($"[{typeof(TSelf).FullName}] needs an authenticated user: check Authentication.IsLogged() first");

        var userHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Convert.ToString(userId, CultureInfo.InvariantCulture)!)));
        return TSelf.GetUserInstance(userId, userHash);
    }
}
