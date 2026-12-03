using Cube.Web.Http;

namespace Cube.Core.Exceptions;

public sealed class ResponseException(string message, Response response) : Exception(message)
{
    public ResponseException(Response response) : this($"Request aborted with status [{response.Status}]", response) { }

    public Response Response { get; } = response;
}
