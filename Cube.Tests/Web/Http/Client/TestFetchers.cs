using Cube.Web.Http.Client;

namespace Cube.Tests.Web.Http.Client;

public sealed class BoundedFetcher : HttpFetcher
{
    public override TimeSpan Timeout => TimeSpan.FromMilliseconds(500);

    public override long MaxBodyBytes => 1000;

    public override int MaxRedirections => 2;

    public override string UserAgent => "Mozilla/5.0 (compatible; cube-cs tests)";
}

public sealed class PublicFetcher : HttpFetcher
{
    public override bool IsPublicOnly => true;
}

public sealed class SameHostFetcher : HttpFetcher
{
    protected override bool HandleRedirection(HttpFetchRequest request, HttpFetchResponse response, Uri nextUrl, int followed) =>
        nextUrl.Host == request.Url.Host && !nextUrl.AbsolutePath.StartsWith("/refused") && base.HandleRedirection(request, response, nextUrl, followed);
}

public sealed class ThrowingRedirectionFetcher : HttpFetcher
{
    protected override bool HandleRedirection(HttpFetchRequest request, HttpFetchResponse response, Uri nextUrl, int followed) =>
        throw new InvalidOperationException($"No redirection expected to [{nextUrl}]");
}

public sealed class FaviconFetcher : HttpFetcher
{
    public override long MaxBodyBytes => 20;
}

public sealed class UnixSocketFetcher(string path) : HttpFetcher
{
    public override string? UnixSocketPath => path;
}

public sealed class ApiKeyFetcher : HttpFetcher
{
    public override IReadOnlyList<string> CredentialHeaders => ["X-Api-Key"];
}

public sealed class DowngradingFetcher : HttpFetcher
{
    public override bool FollowsHttpsToHttp => true;
}
