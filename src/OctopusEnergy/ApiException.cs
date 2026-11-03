using System.Net;

namespace Mjcheetham.OctopusEnergy;

public sealed class ApiException : HttpRequestException
{
    public ApiException(HttpStatusCode statusCode, Uri requestUri, string responseBody)
        : base($"The Octopus Energy API returned {(int)statusCode} ({statusCode}).", null, statusCode)
    {
        RequestUri = requestUri;
        ResponseBody = responseBody;
    }

    public Uri RequestUri { get; }

    public string ResponseBody { get; }
}
