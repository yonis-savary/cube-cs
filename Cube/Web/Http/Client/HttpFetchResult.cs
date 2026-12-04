using System.Diagnostics.CodeAnalysis;

namespace Cube.Web.Http.Client;

public sealed class HttpFetchResult
{
    HttpFetchResult(HttpFetchResponse? response, HttpFetchFailure? failure, string? message)
    {
        Response = response;
        Failure = failure;
        Message = message;
    }

    public HttpFetchResponse? Response { get; }

    public HttpFetchFailure? Failure { get; }

    public string? Message { get; }

    [MemberNotNullWhen(true, nameof(Response))]
    [MemberNotNullWhen(false, nameof(Failure), nameof(Message))]
    public bool IsSuccess => Response is not null;

    public static HttpFetchResult Succeeded(HttpFetchResponse response) => new(response, null, null);

    public static HttpFetchResult Failed(HttpFetchFailure failure, string message) => new(null, failure, message);
}
