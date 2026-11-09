using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Moq;

namespace Mjcheetham.OctopusEnergy.Tests;

public sealed class ProductTariffsTests
{
    private const string ProductCode = "TEST-PRODUCT";
    private const string ProductUrl = "https://api.octopus.energy/v1/products/TEST-PRODUCT/";
    private const string Response = """
        {
          "code":"TEST-PRODUCT",
          "single_register_electricity_tariffs":{
            "_A":{
              "direct_debit_monthly":{"code":"E-1R-TEST-A","standard_unit_rate_inc_vat":10.5},
              "prepayment":{"code":"E-1R-TEST-A"}
            },
            "_B":{"direct_debit_monthly":{"code":"E-1R-TEST-B"}},
            "_C":null,
            "_D":{"prepayment":null}
          },
          "dual_register_electricity_tariffs":{
            "_A":{"direct_debit_monthly":{"code":"E-2R-TEST-A"}}
          },
          "four_rate_ev_electricity_tariffs":{
            "_A":{"special_payment":{"code":"E-4R-TEST-A"}}
          },
          "single_register_gas_tariffs":{
            "_A":{"direct_debit_monthly":{"code":"G-1R-TEST-A"}}
          },
          "sample_quotes":{"_A":{}}
        }
        """;

    [Fact]
    public async Task FlattensEveryOptionFromOneProductLookupWithoutReflection()
    {
        var calls = 0;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            calls++;
            Assert.Equal(ProductUrl, request.RequestUri!.AbsoluteUri);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(Response));
        }));
        using var connection = CreateConnection(httpClient);
        IOctopusClient client = new OctopusClient(connection);

        var tariffs = await client.Products.GetTariffs(ProductCode);

        Assert.All(tariffs, tariff => Assert.Equal(ProductCode, tariff.ProductCode));
        var expected = new[]
        {
            ("E-1R-TEST-A", "electricity", "_A", "single", "direct_debit_monthly"),
            ("E-1R-TEST-A", "electricity", "_A", "single", "prepayment"),
            ("E-1R-TEST-B", "electricity", "_B", "single", "direct_debit_monthly"),
            ("E-2R-TEST-A", "electricity", "_A", "dual", "direct_debit_monthly"),
            ("E-4R-TEST-A", "electricity", "_A", "four-rate-ev", "special_payment"),
            ("G-1R-TEST-A", "gas", "_A", "single", "direct_debit_monthly")
        };
        Assert.Equal(expected, tariffs.Select(tariff =>
            (tariff.Code, tariff.Fuel, tariff.GspGroup, tariff.RegisterType, tariff.PaymentMethod)));
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData("""{"code":"EMPTY"}""")]
    [InlineData("""{"code":"EMPTY","single_register_electricity_tariffs":{},"single_register_gas_tariffs":null}""")]
    [InlineData("""{"code":"EMPTY","single_register_electricity_tariffs":{"_A":null,"_B":{},"_C":{"prepayment":null}}}""")]
    public async Task MissingOrUnavailableTariffsReturnAnEmptyList(string response)
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(response))));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        Assert.Empty(await client.Products.GetTariffs(ProductCode));
    }

    [Theory]
    [InlineData("MiXeD", "products/MiXeD/")]
    [InlineData("P/ ?#+%", "products/P%2F%20%3F%23%2B%25/")]
    public async Task EscapesProductCodesWithoutChangingCase(string code, string endpoint)
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            Assert.Equal("https://api.octopus.energy/v1/" + endpoint, request.RequestUri!.AbsoluteUri);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse("""{"code":"EMPTY"}"""));
        }));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        Assert.Empty(await client.Products.GetTariffs(code));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(".")]
    [InlineData("..")]
    public async Task RejectsInvalidProductCodesBeforeUsingTheConnection(string? code)
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        var client = new OctopusClient(connection.Object);

        await Assert.ThrowsAnyAsync<ArgumentException>(() => client.Products.GetTariffs(code!));

        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task HonorsCancellationBeforeUsingTheConnection()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        var client = new OctopusClient(connection.Object);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.Products.GetTariffs(ProductCode, cts.Token));

        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task PassesCancellationThroughTheProductRequest()
    {
        using var cts = new CancellationTokenSource();
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException("The product request should be cancelled.");
        }));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.Products.GetTariffs(ProductCode, cts.Token));
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"code":"P","single_register_electricity_tariffs":{"_A":{"monthly":{}}}}""")]
    [InlineData("""{"code":"P","single_register_electricity_tariffs":{"_A":{"monthly":{"code":null}}}}""")]
    public async Task RejectsMissingOrNullTariffIdentifiers(string response)
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(response))));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        await Assert.ThrowsAsync<JsonException>(() => client.Products.GetTariffs(ProductCode));
    }

    [Fact]
    public async Task PreservesProductLookupApiErrors()
    {
        const string response = """{"detail":"Product not found."}""";
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(response, HttpStatusCode.NotFound))));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        var exception = await Assert.ThrowsAsync<ApiException>(() => client.Products.GetTariffs(ProductCode));

        Assert.Equal(HttpStatusCode.NotFound, exception.StatusCode);
        Assert.Equal(new Uri(ProductUrl), exception.RequestUri);
        Assert.Equal(response, exception.ResponseBody);
    }

    private static Connection CreateConnection(HttpClient httpClient) =>
        new(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
}
