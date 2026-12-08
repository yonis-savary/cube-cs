using Cube.Core;
using Cube.Events;
using Cube.Security.Events;
using Cube.Web.Http;

namespace Cube.Security;

public sealed class RememberMeLogoutListener : EventListener
{
    public override void Register(EventDispatcher events) =>
        events.On<LoggedOutUser>(_ =>
        {
            if (Scope.Current.Find(typeof(Request)) is Request request)
                RememberMe.Instance.ForgetTokenOf(request);
        });
}
