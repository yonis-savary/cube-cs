namespace Cube.Web.Http.Client;

sealed class HttpFetchException(HttpFetchFailure failure, string message) : Exception(message)
{
    public HttpFetchFailure Failure { get; } = failure;
}
