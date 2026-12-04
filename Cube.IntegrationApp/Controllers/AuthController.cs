using Cube.IntegrationApp.Http;
using Cube.IntegrationApp.Models;
using Cube.Security;
using Cube.Web;
using Cube.Web.Http;
using Cube.Web.Routing;

namespace Cube.IntegrationApp.Controllers;

public sealed class AuthController : Controller
{
    public override void Routes(Router router)
    {
        router.AddRoutes(Route.Post("/login", Login));
        router.Group("/", [typeof(MustBeLogged)], function: logged => logged.AddRoutes(
            Route.Get("/me", Me),
            Route.Post("/logout", Logout)));
    }

    public static async Task<Response> Login(LoginRequest request) =>
        await Authentication.Instance.AttemptAsync(request.Validated<string>("email")!, request.Validated<string>("password"))
            ? Response.Json(Authentication.Instance.User<Customer>())
            : Response.Unauthorized("Wrong email or password");

    public static Customer Me() => Authentication.Instance.User<Customer>();

    public static void Logout() => Authentication.Instance.Logout();
}
