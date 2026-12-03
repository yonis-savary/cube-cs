using Cube.IntegrationApp.Models;
using Cube.Web.Http;
using Cube.Web.Http.Rules;

namespace Cube.IntegrationApp.Http;

public sealed class LoginRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["email"] = Param.Email(),
        ["password"] = Param.String(trim: false),
    });
}

public sealed class StoreProductRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["name"] = Param.String(),
        ["price"] = Param.Float().IsBetween(0.0, 100_000.0),
        ["stock"] = Param.Integer().IsBetween(0L, 10_000L).Optional(),
    });
}

public sealed class PlacePurchaseRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["product"] = Param.Model<Product>(),
        ["quantity"] = Param.Integer().IsBetween(1L, 100L),
    });
}
