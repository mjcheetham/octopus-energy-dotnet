namespace Mjcheetham.OctopusEnergy;

public interface IConnection
{
    Uri BaseAddress { get; }

    Credentials Credentials { get; }

    /// <summary>Deserializes a response using the library's generated JSON metadata.</summary>
    Task<T> Get<T>(Uri endpoint, CancellationToken ct = default)
        where T : class;

    /// <summary>Sends an authenticated request and returns the response body unchanged.</summary>
    Task<string> Send(
        HttpMethod method,
        Uri endpoint,
        string? body = null,
        IReadOnlyDictionary<string, string>? headers = null,
        CancellationToken ct = default);
}
