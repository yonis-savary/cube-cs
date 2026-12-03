using Microsoft.AspNetCore.Http;

namespace Cube.Web.Http;

public sealed record ResponseCookie(string Name, string Value, CookieOptions Options);
