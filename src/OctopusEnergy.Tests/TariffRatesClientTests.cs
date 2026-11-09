using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Moq;

namespace Mjcheetham.OctopusEnergy.Tests;

public sealed class TariffRatesClientTests
{
    private const string ProductCode = "TEST-PRODUCT";
    private const string TariffCode = "TEST-TARIFF";
    private const string RatesUrl =
        "https://api.octopus.energy/v1/products/TEST-PRODUCT/electricity-tariffs/TEST-TARIFF/standard-unit-rates/";
    private const string EmptyPage = """{"count":0,"next":null,"previous":null,"results":[]}""";

    [Theory]
    [InlineData("electricity", "standard-unit-rates")]
    [InlineData("electricity", "day-unit-rates")]
    [InlineData("electricity", "night-unit-rates")]
    [InlineData("electricity", "ev-device-peak-unit-rates")]
    [InlineData("electricity", "ev-device-off-peak-unit-rates")]
    [InlineData("electricity", "standing-charges")]
    [InlineData("gas", "standard-unit-rates")]
    [InlineData("gas", "standing-charges")]
    public async Task UsesTheSharedConnectionAndCorrectPricingEndpoint(string fuel, string resource)
    {
        using var cts = new CancellationTokenSource();
        var ct = cts.Token;
        var endpoint = new Uri($"products/{ProductCode}/{fuel}-tariffs/{TariffCode}/{resource}/?page=2", UriKind.Relative);
        var page = new ApiPage<TariffRate> { Count = 0, Results = [] };
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.Setup(value => value.Get<ApiPage<TariffRate>>(endpoint, ct)).ReturnsAsync(page);
        IOctopusClient client = new OctopusClient(connection.Object);

        var result = await GetRatesClient(client, fuel, resource).GetPage(ProductCode, TariffCode, page: 2, ct: ct);

        Assert.Same(page, result);
        connection.Verify(value => value.Get<ApiPage<TariffRate>>(endpoint, ct), Times.Once);
        connection.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task ReadsPrecisePricesAndNullableValidityWithoutReflection(bool quoted, bool bounded)
    {
        const string excVat = "-0.1234567890123456789";
        const string incVat = "-0.1296296284629629628";
        var excJson = quoted ? $"\"{excVat}\"" : excVat;
        var incJson = quoted ? $"\"{incVat}\"" : incVat;
        var fromJson = bounded ? "\"2026-10-25T01:30:00+0100\"" : "null";
        var toJson = bounded ? "\"2026-10-25T02:00:00Z\"" : "null";
        var paymentJson = bounded ? "\"FUTURE_PAYMENT_METHOD\"" : "null";
        var json = $$"""
            {"count":1,"next":null,"previous":null,"results":[{
              "value_exc_vat":{{excJson}},
              "value_inc_vat":{{incJson}},
              "valid_from":{{fromJson}},
              "valid_to":{{toJson}},
              "payment_method":{{paymentJson}}
            }]}
            """;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(json))));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        TariffRate rate = Assert.Single(await client.Electricity.Tariffs.StandardUnitRates.GetAll(ProductCode, TariffCode));

        Assert.Equal(-0.1234567890123456789m, rate.ValueExcVat);
        Assert.Equal(-0.1296296284629629628m, rate.ValueIncVat);
        if (bounded)
        {
            Assert.Equal(new DateTimeOffset(2026, 10, 25, 1, 30, 0, TimeSpan.FromHours(1)), rate.ValidFrom);
            Assert.Equal(new DateTimeOffset(2026, 10, 25, 2, 0, 0, TimeSpan.Zero), rate.ValidTo);
            Assert.Equal("FUTURE_PAYMENT_METHOD", rate.PaymentMethod);
        }
        else
        {
            Assert.Null(rate.ValidFrom);
            Assert.Null(rate.ValidTo);
            Assert.Null(rate.PaymentMethod);
        }
    }

    [Fact]
    public async Task EscapesBothCodesAndSerializesDateFiltersInvariantly()
    {
        Uri? requestedUri = null;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            requestedUri = request.RequestUri;
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(EmptyPage));
        }));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);
        var request = new TariffRateRequest
        {
            PeriodFrom = new DateTimeOffset(2026, 10, 25, 1, 30, 0, TimeSpan.FromHours(1)),
            PeriodTo = new DateTimeOffset(2026, 10, 25, 2, 0, 0, TimeSpan.Zero),
            PageSize = 1_500
        };
        var originalCulture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            await client.Gas.Tariffs.StandingCharges.GetPage("P/ ?#+%", "T/ ?#+%", request, page: 2);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }

        Assert.NotNull(requestedUri);
        Assert.Equal("/v1/products/P%2F%20%3F%23%2B%25/gas-tariffs/T%2F%20%3F%23%2B%25/standing-charges/",
            requestedUri.AbsolutePath);
        Assert.Contains("%2B01%3A00", requestedUri.Query);
        var query = requestedUri.Query.TrimStart('?').Split('&')
            .Select(parameter => parameter.Split('=', 2))
            .ToDictionary(parameter => parameter[0], parameter => Uri.UnescapeDataString(parameter[1]));
        Assert.Equal(4, query.Count);
        Assert.Equal("2026-10-25T01:30:00.0000000+01:00", query["period_from"]);
        Assert.Equal("2026-10-25T02:00:00.0000000+00:00", query["period_to"]);
        Assert.Equal("1500", query["page_size"]);
        Assert.Equal("2", query["page"]);
    }

    [Fact]
    public async Task GetPageReturnsMetadataWithoutFollowingNext()
    {
        var calls = 0;
        const string json = """{"count":250,"next":"?page=3","previous":"?page=1","results":[]}""";
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            calls++;
            Assert.Equal("?page=2", request.RequestUri!.Query);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(json));
        }));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        var page = await client.Electricity.Tariffs.StandardUnitRates.GetPage(ProductCode, TariffCode, page: 2);

        Assert.Equal(250, page.Count);
        Assert.Equal(new Uri("?page=3", UriKind.Relative), page.Next);
        Assert.Equal(new Uri("?page=1", UriKind.Relative), page.Previous);
        Assert.Empty(page.Results);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(RatesUrl + "?page=2")]
    [InlineData("?page=2")]
    public async Task GetAllFollowsPaginationAndPreservesServerOrder(string next)
    {
        var uris = new List<Uri>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            uris.Add(request.RequestUri!);
            var json = uris.Count switch
            {
                1 => CreatePage(30m, next),
                2 => CreatePage(10m),
                _ => throw new InvalidOperationException("Unexpected page request.")
            };
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(json));
        }));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        var rates = await client.Electricity.Tariffs.StandardUnitRates.GetAll(ProductCode, TariffCode);

        Assert.Equal([30m, 10m], rates.Select(rate => rate.ValueExcVat));
        Assert.Equal([RatesUrl, RatesUrl + "?page=2"], uris.Select(uri => uri.AbsoluteUri));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(".")]
    [InlineData("..")]
    public async Task RejectsInvalidProductOrTariffCodesBeforeRequesting(string? code)
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        var rates = new OctopusClient(connection.Object).Electricity.Tariffs.StandardUnitRates;

        await Assert.ThrowsAnyAsync<ArgumentException>(() => rates.GetPage(code!, TariffCode));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => rates.GetPage(ProductCode, code!));

        connection.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("missing-from")]
    [InlineData("reversed-period")]
    [InlineData("small-page-size")]
    [InlineData("large-page-size")]
    [InlineData("invalid-page")]
    public async Task RejectsInvalidRequestsBeforeUsingTheConnection(string scenario)
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        var rates = new OctopusClient(connection.Object).Gas.Tariffs.StandardUnitRates;
        var request = scenario switch
        {
            "missing-from" => new TariffRateRequest { PeriodTo = DateTimeOffset.UnixEpoch },
            "reversed-period" => new TariffRateRequest
            {
                PeriodFrom = DateTimeOffset.UnixEpoch.AddDays(1),
                PeriodTo = DateTimeOffset.UnixEpoch
            },
            "small-page-size" => new TariffRateRequest { PageSize = 0 },
            "large-page-size" => new TariffRateRequest { PageSize = 1_501 },
            _ => new TariffRateRequest()
        };

        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            rates.GetPage(ProductCode, TariffCode, request, page: scenario == "invalid-page" ? 0 : 1));

        connection.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HonorsCancellationBeforeUsingTheConnection(bool all)
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        var rates = new OctopusClient(connection.Object).Electricity.Tariffs.StandingCharges;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => all
            ? (Task)rates.GetAll(ProductCode, TariffCode, ct: cts.Token)
            : rates.GetPage(ProductCode, TariffCode, ct: cts.Token));

        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task HonorsCancellationBetweenPages()
    {
        using var cts = new CancellationTokenSource();
        var ct = cts.Token;
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.SetupGet(value => value.BaseAddress).Returns(new Uri("https://api.octopus.energy/v1/"));
        connection.Setup(value => value.Get<ApiPage<TariffRate>>(new Uri(RatesUrl), ct))
            .Callback(() => cts.Cancel())
            .ReturnsAsync(new ApiPage<TariffRate>
            {
                Count = 2,
                Next = new Uri("?page=2", UriKind.Relative),
                Results = []
            });
        var rates = new OctopusClient(connection.Object).Electricity.Tariffs.StandardUnitRates;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rates.GetAll(ProductCode, TariffCode, ct: ct));

        connection.Verify(value => value.Get<ApiPage<TariffRate>>(It.IsAny<Uri>(), ct), Times.Once);
    }

    [Fact]
    public async Task RejectsRepeatedPaginationLinks()
    {
        var calls = 0;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
        {
            calls++;
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(CreatePage(20m, "?page=2")));
        }));
        using var connection = CreateConnection(httpClient);
        var rates = new OctopusClient(connection).Electricity.Tariffs.StandardUnitRates;

        await Assert.ThrowsAsync<InvalidOperationException>(() => rates.GetAll(ProductCode, TariffCode));

        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task RejectsPaginationOutsideTheConfiguredApi()
    {
        var calls = 0;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
        {
            calls++;
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(
                CreatePage(20m, "https://elsewhere.example/v1/prices/?page=2")));
        }));
        using var connection = CreateConnection(httpClient);
        var rates = new OctopusClient(connection).Electricity.Tariffs.StandardUnitRates;

        await Assert.ThrowsAsync<ArgumentException>(() => rates.GetAll(ProductCode, TariffCode));

        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task PreservesApiErrors()
    {
        const string response = """{"detail":"Tariff not found."}""";
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(response, HttpStatusCode.NotFound))));
        using var connection = CreateConnection(httpClient);
        var rates = new OctopusClient(connection).Electricity.Tariffs.StandardUnitRates;

        var exception = await Assert.ThrowsAsync<ApiException>(() => rates.GetPage(ProductCode, TariffCode));

        Assert.Equal(HttpStatusCode.NotFound, exception.StatusCode);
        Assert.Equal(new Uri(RatesUrl), exception.RequestUri);
        Assert.Equal(response, exception.ResponseBody);
    }

    [Theory]
    [InlineData("""{"value_exc_vat":10,"value_inc_vat":null,"valid_from":null,"valid_to":null,"payment_method":null}""")]
    [InlineData("""{"value_inc_vat":10,"valid_from":null,"valid_to":null,"payment_method":null}""")]
    public async Task RejectsInvalidPriceRecords(string record)
    {
        var json = $$"""{"count":1,"results":[{{record}}]}""";
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(json))));
        using var connection = CreateConnection(httpClient);
        var rates = new OctopusClient(connection).Gas.Tariffs.StandingCharges;

        await Assert.ThrowsAsync<JsonException>(() => rates.GetPage(ProductCode, TariffCode));
    }

    private static ITariffRatesClient GetRatesClient(IOctopusClient client, string fuel, string resource)
    {
        if (fuel == "gas")
        {
            return resource == "standing-charges" ? client.Gas.Tariffs.StandingCharges : client.Gas.Tariffs.StandardUnitRates;
        }

        return resource switch
        {
            "standard-unit-rates" => client.Electricity.Tariffs.StandardUnitRates,
            "day-unit-rates" => client.Electricity.Tariffs.DayUnitRates,
            "night-unit-rates" => client.Electricity.Tariffs.NightUnitRates,
            "ev-device-peak-unit-rates" => client.Electricity.Tariffs.EvDevicePeakUnitRates,
            "ev-device-off-peak-unit-rates" => client.Electricity.Tariffs.EvDeviceOffPeakUnitRates,
            _ => client.Electricity.Tariffs.StandingCharges
        };
    }

    private static Connection CreateConnection(HttpClient httpClient) =>
        new(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));

    private static string CreatePage(decimal value, string? next = null)
    {
        var nextJson = next is null ? "null" : $"\"{next}\"";
        var amount = value.ToString(CultureInfo.InvariantCulture);
        return $$"""
            {"count":2,"next":{{nextJson}},"previous":null,"results":[{
              "value_exc_vat":{{amount}},"value_inc_vat":{{amount}},
              "valid_from":"2026-10-01T00:00:00Z","valid_to":null,"payment_method":null
            }]}
            """;
    }
}
