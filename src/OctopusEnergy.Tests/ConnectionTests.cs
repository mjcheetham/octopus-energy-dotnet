using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Mjcheetham.OctopusEnergy.Tests;

public sealed class ConnectionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RequiresAProductHeaderForOwnedAndSharedHttpClients(bool sharedHttpClient)
    {
        ProductHeaderValue userAgent = null!;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            throw new InvalidOperationException("No request should be sent during construction.")));
        var credentials = new Credentials("test-api-key");

        var exception = Assert.Throws<ArgumentNullException>(() =>
        {
            using var connection = sharedHttpClient
                ? new Connection(userAgent, httpClient, credentials)
                : new Connection(userAgent, credentials);
        });

        Assert.Equal(nameof(userAgent), exception.ParamName);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Found)]
    public async Task PreservesFailedResponseStatusUriAndBody(HttpStatusCode statusCode)
    {
        const string body = """{"detail":"An example API failure."}""";
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(body, statusCode))));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            client.Electricity.Consumption.GetAll("1234567890123", "METER123"));

        Assert.Equal(statusCode, exception.StatusCode);
        Assert.Equal(
            new Uri("https://api.octopus.energy/v1/electricity-meter-points/1234567890123/meters/METER123/consumption/"),
            exception.RequestUri);
        Assert.Equal(body, exception.ResponseBody);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("not JSON")]
    [InlineData("""{"count":0}""")]
    [InlineData("""{"count":0,"results":null}""")]
    [InlineData("""{"count":1,"results":[{"consumption":0.1,"interval_start":42,"interval_end":"2026-11-01T00:30:00Z"}]}""")]
    public async Task RejectsInvalidResponsePayloads(string json)
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(json))));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        await Assert.ThrowsAsync<JsonException>(() =>
            client.Electricity.Consumption.GetAll("1234567890123", "METER123"));
    }

    [Fact]
    public async Task RejectsUnregisteredJsonTypesBeforeSending()
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            throw new InvalidOperationException("An unregistered response type must not be requested.")));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            connection.Get<Dictionary<string, string>>(new Uri("products/", UriKind.Relative)));
    }

    [Fact]
    public async Task SendsRawBodiesAndCustomHeadersWithoutJsonDeserialization()
    {
        const string body = """{"query":"example"}""";
        using var httpClient = new HttpClient(new StubHttpMessageHandler(async (request, ct) =>
        {
            Assert.Equal(HttpMethod.Patch, request.Method);
            Assert.Equal("https://api.octopus.energy/v1/graphql/", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
            Assert.Equal("text/plain", Assert.Single(request.Headers.Accept).MediaType);
            Assert.Equal("text/plain", request.Content!.Headers.ContentType?.MediaType);
            Assert.Equal(body, await request.Content.ReadAsStringAsync(ct));
            return StubHttpMessageHandler.JsonResponse("not JSON\n");
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));

        var response = await connection.Send(HttpMethod.Patch, new Uri("graphql/", UriKind.Relative), body,
            new Dictionary<string, string> { ["Accept"] = "text/plain", ["Content-Type"] = "text/plain" });

        Assert.Equal("not JSON\n", response);
    }

    [Theory]
    [InlineData("Authorization", "Basic alternate")]
    [InlineData("Host", "other.example")]
    [InlineData("X-Example", "one\r\ntwo")]
    public async Task RejectsUnsafeRawHeadersBeforeSending(string name, string value)
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            throw new InvalidOperationException("An unsafe request must not be sent.")));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            connection.Send(HttpMethod.Get, new Uri("products/", UriKind.Relative),
                headers: new Dictionary<string, string> { [name] = value }));
    }

    [Theory]
    [InlineData(null, "usage-tool")]
    [InlineData("1.2.3", "usage-tool/1.2.3")]
    public async Task UsesCallerProductHeaderForTypedAndRawRequestsWithoutChangingHttpClientDefaults(
        string? version, string expectedUserAgent)
    {
        var userAgents = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            userAgents.Add(request.Headers.UserAgent.ToString());
            return Task.FromResult(StubHttpMessageHandler.JsonResponse("""{"count":0,"results":[]}"""));
        }));
        httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("shared-client", "9.0"));
        using var connection = new Connection(
            new ProductHeaderValue("usage-tool", version), httpClient, new Credentials("test-api-key"));

        await connection.Get<ApiPage<ConsumptionReading>>(new Uri("consumption/", UriKind.Relative));
        await connection.Send(HttpMethod.Get, new Uri("products/", UriKind.Relative));

        Assert.Equal([expectedUserAgent, expectedUserAgent], userAgents);
        Assert.Equal("shared-client/9.0", httpClient.DefaultRequestHeaders.UserAgent.ToString());
    }

    [Fact]
    public async Task KeepsCallerOwnedHttpClientUsableAndPreservesItsDefaults()
    {
        var authorizationHeaders = new List<string>();
        var uris = new List<Uri>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);

            if (uris.Count == 0)
            {
                Assert.Contains(request.Headers.Accept, header => header.MediaType == "application/json");
                Assert.Equal("octo-tests", request.Headers.UserAgent.ToString());
            }

            authorizationHeaders.Add(request.Headers.Authorization!.ToString());
            uris.Add(request.RequestUri!);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse("""{"count":0,"results":[]}"""));
        }));
        httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "test-caller-token");
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"),
            new Uri("https://energy.example/api/v1"));
        var client = new OctopusClient(connection);

        await client.Gas.Consumption.GetAll("1234567890", "GAS123");
        connection.Dispose();
        using var response = await httpClient.GetAsync("https://energy.example/other-resource/");

        Assert.StartsWith("Basic ", authorizationHeaders[0]);
        Assert.Equal("test-api-key:", Encoding.UTF8.GetString(
            Convert.FromBase64String(authorizationHeaders[0]["Basic ".Length..])));
        Assert.Equal("Bearer test-caller-token", authorizationHeaders[1]);
        Assert.Equal("https://energy.example/api/v1/gas-meter-points/1234567890/meters/GAS123/consumption/",
            uris[0].AbsoluteUri);
        Assert.True(response.IsSuccessStatusCode);
    }
}
