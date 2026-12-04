using System.Text;
using Cube.Core;
using Cube.Web.Routing;

namespace Cube.Web.Http.Client;

public sealed class HttpMocks : Component<HttpMocks>
{
    readonly Dictionary<Type, Route[]> routes = [];

    public HttpMocks Mock<TFetcher>(params IEnumerable<Route> answering) where TFetcher : HttpFetcher
    {
        routes[typeof(TFetcher)] = [.. answering];
        return this;
    }

    public bool Mocks(Type fetcherType) => routes.ContainsKey(fetcherType);

    public async Task<HttpFetchResponse> Answer(Type fetcherType, HttpFetchRequest request)
    {
        var routed = new Request(
            request.Method,
            request.Url.PathAndQuery,
            headers: new Dictionary<string, string>(request.Headers) { ["Host"] = request.Url.Authority },
            body: Encoding.UTF8.GetString(request.Body ?? []),
            scheme: request.Url.Scheme,
            rawBody: request.Body);

        var route = routes[fetcherType].FirstOrDefault(candidate => candidate.AcceptsMethod(routed.Method) && candidate.MatchPath(routed.Path) is not null);
        if (route is null)
            return new HttpFetchResponse(StatusCode.NotFound, new Dictionary<string, string>(), [], request.Url);

        routed.SlugValues = route.MatchPath(routed.Path)!;
        var response = await route.Invoke(routed);
        var body = response.FilePath is { } file ? await File.ReadAllBytesAsync(file) : response.Content ?? Encoding.UTF8.GetBytes(response.Body);
        return new HttpFetchResponse(response.Status, response.Headers, body, request.Url);
    }
}
