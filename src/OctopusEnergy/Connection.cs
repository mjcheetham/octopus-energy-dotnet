using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Mjcheetham.OctopusEnergy;

public sealed class Connection : IConnection, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly AuthenticationHeaderValue _authorization;
    private readonly ProductInfoHeaderValue _userAgent;
    private bool _disposed;

    public Connection(ProductHeaderValue userAgent, Credentials credentials, Uri? baseAddress = null)
        : this(credentials, baseAddress, null, userAgent)
    {
    }

    public Connection(
        ProductHeaderValue userAgent, HttpClient httpClient, Credentials credentials, Uri? baseAddress = null)
        : this(credentials, baseAddress, httpClient ?? throw new ArgumentNullException(nameof(httpClient)), userAgent)
    {
    }

    private Connection(
        Credentials credentials, Uri? baseAddress, HttpClient? httpClient, ProductHeaderValue userAgent)
    {
        ArgumentNullException.ThrowIfNull(userAgent);
        ArgumentNullException.ThrowIfNull(credentials);

        baseAddress ??= new Uri("https://api.octopus.energy/v1/");

        if (!baseAddress.IsAbsoluteUri
            || baseAddress.Scheme != Uri.UriSchemeHttps
            || baseAddress.UserInfo.Length != 0
            || baseAddress.Query.Length != 0
            || baseAddress.Fragment.Length != 0)
        {
            throw new ArgumentException(
                "The base address must be an absolute HTTPS URI without credentials, a query, or a fragment.",
                nameof(baseAddress));
        }

        BaseAddress = new Uri(baseAddress.AbsoluteUri.TrimEnd('/') + "/");
        Credentials = credentials;
        _authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials.ApiKey + ":")));
        _userAgent = new(userAgent.Name, userAgent.Version);
        _ownsHttpClient = httpClient is null;
        _httpClient = httpClient ?? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
    }

    public Uri BaseAddress { get; }

    public Credentials Credentials { get; }

    public async Task<T> Get<T>(Uri endpoint, CancellationToken ct = default)
        where T : class
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(endpoint);
        ct.ThrowIfCancellationRequested();

        var typeInfo = ApiJsonSerializerContext.Default.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
            ?? throw new NotSupportedException($"No JSON metadata has been generated for {typeof(T)}.");

        using var response = await SendRequest(HttpMethod.Get, endpoint, null, null, ct).ConfigureAwait(false);
        return await response.Content.ReadFromJsonAsync(typeInfo, ct).ConfigureAwait(false)
            ?? throw new JsonException("The Octopus Energy API returned a null response.");
    }

    public async Task<string> Send(
        HttpMethod method,
        Uri endpoint,
        string? body = null,
        IReadOnlyDictionary<string, string>? headers = null,
        CancellationToken ct = default)
    {
        using var response = await SendRequest(method, endpoint, body, headers, ct).ConfigureAwait(false);
        return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendRequest(
        HttpMethod method,
        Uri endpoint,
        string? body,
        IReadOnlyDictionary<string, string>? headers,
        CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(endpoint);
        ct.ThrowIfCancellationRequested();

        var uri = new Uri(BaseAddress, endpoint);

        if (uri.Scheme != BaseAddress.Scheme
            || !string.Equals(uri.Host, BaseAddress.Host, StringComparison.OrdinalIgnoreCase)
            || uri.Port != BaseAddress.Port
            || uri.UserInfo.Length != 0
            || uri.Fragment.Length != 0
            || !uri.AbsolutePath.StartsWith(BaseAddress.AbsolutePath, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "The endpoint must be within the configured API base address.", nameof(endpoint));
        }

        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = _authorization;
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.Add(_userAgent);

        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        if (headers is not null)
        {
            foreach (var header in headers)
            {
                if (string.Equals(header.Key, "Authorization", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(header.Key, "Host", StringComparison.OrdinalIgnoreCase)
                    || header.Value.Contains('\r') || header.Value.Contains('\n'))
                {
                    throw new ArgumentException(
                        "Authorization and Host overrides, and header values with newlines, are not allowed.",
                        nameof(headers));
                }

                if (request.Headers.TryAddWithoutValidation(header.Key, header.Value))
                {
                    request.Headers.Remove(header.Key);
                    request.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
                else
                {
                    request.Content ??= new ByteArrayContent([]);
                    request.Content.Headers.Remove(header.Key);

                    if (!request.Content.Headers.TryAddWithoutValidation(header.Key, header.Value))
                    {
                        throw new ArgumentException($"Invalid header name: {header.Key}.", nameof(headers));
                    }
                }
            }
        }

        var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        try
        {
            var responseBody = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw new ApiException(response.StatusCode, uri, responseBody);
        }
        finally
        {
            response.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}
