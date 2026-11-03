using System.Globalization;
using System.Net.Http.Headers;
using Moq;

namespace Mjcheetham.OctopusEnergy.Tests;

public sealed class ConsumptionClientTests
{
    private const string EmptyPage = """{"count":0,"next":null,"previous":null,"results":[]}""";
    private const string ConsumptionUrl = "https://api.octopus.energy/v1/electricity-meter-points/1234567890123/meters/METER123/consumption/";

    [Fact]
    public async Task UsesTheInjectedConnectionAndCancellationTokenForBothFuels()
    {
        using var cts = new CancellationTokenSource();
        var ct = cts.Token;
        var electricityUri = new Uri(ConsumptionUrl);
        var gasUri = new Uri("https://api.octopus.energy/v1/gas-meter-points/1234567890/meters/GAS123/consumption/");
        var page = new ApiPage<ConsumptionReading> { Count = 0, Results = [] };
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.SetupGet(value => value.BaseAddress).Returns(new Uri("https://api.octopus.energy/v1/"));
        connection.Setup(value => value.Get<ApiPage<ConsumptionReading>>(electricityUri, ct)).ReturnsAsync(page);
        connection.Setup(value => value.Get<ApiPage<ConsumptionReading>>(gasUri, ct)).ReturnsAsync(page);
        IOctopusClient client = new OctopusClient(connection.Object);

        var electricity = await client.Electricity.Consumption.GetAll("1234567890123", "METER123", ct: ct);
        var gas = await client.Gas.Consumption.GetAll("1234567890", "GAS123", ct: ct);

        Assert.Empty(electricity);
        Assert.Empty(gas);
        connection.Verify(value => value.Get<ApiPage<ConsumptionReading>>(electricityUri, ct), Times.Once);
        connection.Verify(value => value.Get<ApiPage<ConsumptionReading>>(gasUri, ct), Times.Once);
    }

    [Fact]
    public async Task EscapesIdentifiersAndSerializesFiltersWithExplicitOffsets()
    {
        Uri? requestedUri = null;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            requestedUri = request.RequestUri;
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(EmptyPage));
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);
        var request = new ConsumptionRequest
        {
            PeriodFrom = new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.FromHours(1)),
            PeriodTo = new DateTimeOffset(2026, 3, 29, 2, 0, 0, TimeSpan.Zero),
            PageSize = 25_000,
            OrderBy = ConsumptionOrder.OldestFirst,
            GroupBy = ConsumptionGrouping.Day
        };
        var originalCulture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            await client.Electricity.Consumption.GetPage("123/456", "METER ?#+%", request, page: 2);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }

        Assert.NotNull(requestedUri);
        Assert.Equal("/v1/electricity-meter-points/123%2F456/meters/METER%20%3F%23%2B%25/consumption/",
            requestedUri.AbsolutePath);
        Assert.Contains("%2B01%3A00", requestedUri.Query);
        var query = requestedUri.Query.TrimStart('?').Split('&')
            .Select(parameter => parameter.Split('=', 2))
            .ToDictionary(parameter => parameter[0], parameter => Uri.UnescapeDataString(parameter[1]));

        Assert.Equal("2026-03-29T01:00:00.0000000+01:00", query["period_from"]);
        Assert.Equal("2026-03-29T02:00:00.0000000+00:00", query["period_to"]);
        Assert.Equal("25000", query["page_size"]);
        Assert.Equal("period", query["order_by"]);
        Assert.Equal("day", query["group_by"]);
        Assert.Equal("2", query["page"]);
    }

    [Theory]
    [InlineData(ConsumptionGrouping.Hour, "hour")]
    [InlineData(ConsumptionGrouping.Quarter, "quarter")]
    public async Task SupportsAggregationAndNewestFirstOrdering(ConsumptionGrouping grouping, string expectedGrouping)
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            Assert.Contains($"group_by={expectedGrouping}", request.RequestUri!.Query);
            Assert.Contains("order_by=-period", request.RequestUri.Query);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(EmptyPage));
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        await client.Gas.Consumption.GetAll("1234567890", "GAS123", new ConsumptionRequest
        {
            GroupBy = grouping,
            OrderBy = ConsumptionOrder.NewestFirst
        });
    }

    [Theory]
    [InlineData("0.1234567890123456789", "+01:00")]
    [InlineData("\"0.1234567890123456789\"", "+0100")]
    public async Task ReadsPreciseConsumptionAndPreservesOffsetsAcrossDst(string consumption, string offset)
    {
        var json = $$"""
            {
              "count": 1,
              "next": null,
              "previous": null,
              "results": [{
                "consumption": {{consumption}},
                "interval_start": "2026-10-25T01:30:00{{offset}}",
                "interval_end": "2026-10-25T01:00:00Z"
              }]
            }
            """;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(json))));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        var readings = await client.Gas.Consumption.GetAll("1234567890", "GAS123");

        var reading = Assert.Single(readings);
        Assert.Equal(0.1234567890123456789m, reading.Consumption);
        Assert.Equal(TimeSpan.FromHours(1), reading.IntervalStart.Offset);
        Assert.Equal(TimeSpan.Zero, reading.IntervalEnd.Offset);
        Assert.Equal(TimeSpan.FromMinutes(30), reading.IntervalEnd - reading.IntervalStart);
    }

    [Theory]
    [InlineData(ConsumptionUrl + "?page=2")]
    [InlineData("?page=2")]
    public async Task FollowsPaginationLinksAndPreservesServerOrder(string next)
    {
        var uris = new List<Uri>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            uris.Add(request.RequestUri!);
            var json = uris.Count switch
            {
                1 => CreatePage(3m, next),
                2 => CreatePage(2m, "?page=3"),
                3 => CreatePage(1m, null),
                _ => throw new InvalidOperationException("Unexpected page request.")
            };
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(json));
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        var readings = await client.Electricity.Consumption.GetAll("1234567890123", "METER123");

        Assert.Equal([3m, 2m, 1m], readings.Select(reading => reading.Consumption));
        Assert.Equal(
            [ConsumptionUrl, ConsumptionUrl + "?page=2", ConsumptionUrl + "?page=3"],
            uris.Select(uri => uri.AbsoluteUri));
    }

    [Fact]
    public async Task GetPageReturnsMetadataWithoutFollowingNext()
    {
        var calls = 0;
        var json = $$"""
            {
              "count": 48,
              "next": "{{ConsumptionUrl}}?page=3",
              "previous": "{{ConsumptionUrl}}?page=1",
              "results": []
            }
            """;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            calls++;
            Assert.Equal("?page=2", request.RequestUri!.Query);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(json));
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        var page = await client.Electricity.Consumption.GetPage("1234567890123", "METER123", page: 2);

        Assert.Equal(48, page.Count);
        Assert.Equal(new Uri(ConsumptionUrl + "?page=3"), page.Next);
        Assert.Equal(new Uri(ConsumptionUrl + "?page=1"), page.Previous);
        Assert.Empty(page.Results);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectsMissingOrReversedDateRangesBeforeSending(bool includeFrom)
    {
        var calls = 0;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
        {
            calls++;
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(EmptyPage));
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);
        var request = new ConsumptionRequest
        {
            PeriodFrom = includeFrom ? DateTimeOffset.UnixEpoch.AddDays(1) : null,
            PeriodTo = DateTimeOffset.UnixEpoch
        };

        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.Electricity.Consumption.GetAll("1234567890123", "METER123", request));

        Assert.Equal(0, calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(25_001)]
    public async Task RejectsOutOfRangePageSizesBeforeSending(int pageSize)
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            throw new InvalidOperationException("An invalid request must not be sent.")));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.Electricity.Consumption.GetAll("1234567890123", "METER123",
                new ConsumptionRequest { PageSize = pageSize }));
    }

    [Fact]
    public async Task RejectsPathTraversalIdentifiersBeforeSending()
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            throw new InvalidOperationException("An invalid request must not be sent.")));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.Electricity.Consumption.GetAll("..", "METER123"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.Electricity.Consumption.GetAll("1234567890123", ".."));
    }

    [Fact]
    public async Task HonorsCancellationBeforeSending()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            throw new InvalidOperationException("A cancelled request must not be sent.")));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.Electricity.Consumption.GetAll("1234567890123", "METER123",
                ct: cts.Token));
    }

    [Fact]
    public async Task PropagatesCancellationToInFlightSubsequentPages()
    {
        using var cts = new CancellationTokenSource();
        var secondPageStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        using var httpClient = new HttpClient(new StubHttpMessageHandler(async (_, ct) =>
        {
            calls++;

            if (calls == 1)
            {
                return StubHttpMessageHandler.JsonResponse(CreatePage(1m, "?page=2"));
            }

            secondPageStarted.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return StubHttpMessageHandler.JsonResponse(EmptyPage);
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);
        var pending = client.Electricity.Consumption.GetAll("1234567890123", "METER123",
            ct: cts.Token);

        await secondPageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData("https://other.example/v1/consumption/")]
    [InlineData("http://api.octopus.energy/v1/consumption/")]
    [InlineData("https://api.octopus.energy/outside-api/")]
    public async Task RejectsUntrustedPaginationLinksBeforeSendingCredentials(string next)
    {
        var calls = 0;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
        {
            calls++;
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(CreatePage(1m, next)));
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.Electricity.Consumption.GetAll("1234567890123", "METER123"));

        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task RejectsPaginationCycles()
    {
        var calls = 0;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
        {
            calls++;
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(CreatePage(1m, "?page=2")));
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.Electricity.Consumption.GetAll("1234567890123", "METER123"));

        Assert.Equal(2, calls);
    }

    private static string CreatePage(decimal consumption, string? next)
    {
        var nextJson = next is null ? "null" : $"\"{next}\"";
        return $$"""
            {
              "count": 3,
              "next": {{nextJson}},
              "previous": null,
              "results": [{
                "consumption": {{consumption.ToString(CultureInfo.InvariantCulture)}},
                "interval_start": "2026-11-01T00:00:00Z",
                "interval_end": "2026-11-01T00:30:00Z"
              }]
            }
            """;
    }
}
