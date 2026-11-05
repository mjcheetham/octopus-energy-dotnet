using System.Net.Http.Headers;
using Mjcheetham.OctopusEnergy.Cli;

namespace Mjcheetham.OctopusEnergy.Tests;

[Collection(nameof(CliConsoleCollection))]
public sealed class ConsumptionGroupingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitElectricityHalfHourlyOmitsTheGroupingParameter(bool paged)
    {
        var calls = 0;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            calls++;
            Assert.Empty(request.RequestUri!.Query);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse("""{"count":0,"results":[]}"""));
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);
        var request = new ConsumptionRequest { GroupBy = ConsumptionGrouping.HalfHourly };

        if (paged)
        {
            await client.Electricity.Consumption.GetPage("1234567890123", "METER123", request);
        }
        else
        {
            await client.Electricity.Consumption.GetAll("1234567890123", "METER123", request);
        }

        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GasRejectsExplicitHalfHourlyBeforeSending(bool paged)
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            throw new InvalidOperationException("Invalid gas grouping must not be requested.")));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);
        var request = new ConsumptionRequest { GroupBy = ConsumptionGrouping.HalfHourly };

        await Assert.ThrowsAsync<ArgumentException>(() => paged
            ? (Task)client.Gas.Consumption.GetPage("1234567890", "GAS123", request)
            : client.Gas.Consumption.GetAll("1234567890", "GAS123", request));
    }

    [Theory]
    [InlineData("electricity", 0, 1)]
    [InlineData("gas", 2, 0)]
    public async Task CliValidatesHalfHourlyAgainstTheFuelClient(string fuel, int expectedCode, int expectedRequests)
    {
        var calls = 0;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            calls++;
            Assert.DoesNotContain("group_by", request.RequestUri!.Query);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse("""{"count":0,"results":[]}"""));
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        using var console = new ConsoleCapture();

        using var app = new CliApplication(connection, console);
        var code = await app.RunAsync(
            ["usage", fuel, "1234567890", "--serial", "METER123", "--group-by", "half-hourly"]);

        Assert.Equal(expectedCode, code);
        Assert.Equal(expectedRequests, calls);
    }
}
