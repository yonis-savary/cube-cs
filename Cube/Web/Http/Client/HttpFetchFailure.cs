namespace Cube.Web.Http.Client;

public enum HttpFetchFailure
{
    InvalidUrl,
    InvalidHeader,
    NonPublicAddress,
    Unreachable,
    Timeout,
    TooLarge,
}
