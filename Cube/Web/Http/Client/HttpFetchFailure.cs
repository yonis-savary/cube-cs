namespace Cube.Web.Http.Client;

public enum HttpFetchFailure
{
    InvalidUrl,
    NonPublicAddress,
    Unreachable,
    Timeout,
    TooLarge,
}
