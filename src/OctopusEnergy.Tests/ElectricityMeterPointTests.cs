using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Moq;
using Mjcheetham.OctopusEnergy.Cli;

namespace Mjcheetham.OctopusEnergy.Tests;

[Collection(nameof(CliConsoleCollection))]
public sealed class ElectricityMeterPointTests
{
    private const string Response = """{"mpan":"0012345678901","gsp":"_A","profile_class":1}""";

    [Theory]
    [InlineData("0012345678901", "electricity-meter-points/0012345678901/")]
    [InlineData("12/34 ?#+%", "electricity-meter-points/12%2F34%20%3F%23%2B%25/")]
    public async Task UsesInjectedConnectionWithAnEscapedMpanAndCancellationToken(string mpan, string expectedEndpoint)
    {
        using var cts = new CancellationTokenSource();
        var ct = cts.Token;
        var endpoint = new Uri(expectedEndpoint, UriKind.Relative);
        var meterPoint = new ElectricityMeterPointDetails { Mpan = mpan, Gsp = "_A", ProfileClass = 1 };
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.Setup(value => value.Get<ElectricityMeterPointDetails>(endpoint, ct)).ReturnsAsync(meterPoint);
        IOctopusClient client = new OctopusClient(connection.Object);

        var result = await client.Electricity.MeterPoints.Get(mpan, ct);

        Assert.Same(meterPoint, result);
        connection.Verify(value => value.Get<ElectricityMeterPointDetails>(endpoint, ct), Times.Once);
        connection.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(".")]
    [InlineData("..")]
    public async Task RejectsInvalidMpansBeforeRequesting(string? mpan)
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        var client = new OctopusClient(connection.Object);

        await Assert.ThrowsAnyAsync<ArgumentException>(() => client.Electricity.MeterPoints.Get(mpan!));

        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task HonorsCancellationBeforeLookingUpAnMpan()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        var client = new OctopusClient(connection.Object);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.Electricity.MeterPoints.Get("0012345678901", cts.Token));

        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ReadsGspAndProfileClassWithoutRequiringAccountMeterFields()
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://api.octopus.energy/v1/electricity-meter-points/0012345678901/",
                request.RequestUri!.AbsoluteUri);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(Response));
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        ElectricityMeterPointDetails meterPoint = await client.Electricity.MeterPoints.Get("0012345678901");

        Assert.Equal("0012345678901", meterPoint.Mpan);
        Assert.Equal("_A", meterPoint.Gsp);
        Assert.Equal(1, meterPoint.ProfileClass);
    }

    [Theory]
    [InlineData("""{"gsp":"_A","profile_class":1}""")]
    [InlineData("""{"mpan":"0012345678901","profile_class":1}""")]
    [InlineData("""{"mpan":"0012345678901","gsp":null,"profile_class":1}""")]
    [InlineData("""{"mpan":"0012345678901","gsp":"_A"}""")]
    public async Task RejectsInvalidLookupResponses(string response)
    {
        using var httpClient = CreateHttpClient(response);
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        await Assert.ThrowsAsync<JsonException>(() => client.Electricity.MeterPoints.Get("0012345678901"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("json")]
    [InlineData("table")]
    [InlineData("tsv")]
    public async Task CliLooksUpElectricityMetadataWithTheMpanFlag(string? outputFormat)
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            Assert.Equal("https://api.octopus.energy/v1/electricity-meter-points/0012345678901/",
                request.RequestUri!.AbsoluteUri);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(Response));
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection, console);
        string[] args = outputFormat is null
            ? ["meter-point", "view", "--mpan", "0012345678901"]
            : ["meter-point", "view", "--mpan", "0012345678901", "--output", outputFormat];

        int code = await app.RunAsync(args);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());
        string output = console.Output.ToString();

        if (outputFormat is null or "json")
        {
            using var json = JsonDocument.Parse(output);
            Assert.Equal("0012345678901", json.RootElement.GetProperty("mpan").GetString());
            Assert.Equal("_A", json.RootElement.GetProperty("gsp").GetString());
            Assert.Equal(1, json.RootElement.GetProperty("profile_class").GetInt32());
        }
        else if (outputFormat == "tsv")
        {
            Assert.Equal("0012345678901\t_A\t1" + Environment.NewLine, output);
        }
        else
        {
            string[][] expected =
            [
                ["MPAN", "GSP GROUP", "PROFILE CLASS"],
                ["0012345678901", "_A", "1"]
            ];
            Assert.Equal(expected, console.GetTableRows());
        }
    }

    [Fact]
    public async Task CliRequiresTheMpanFlagBeforeRequesting()
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, console);

        int code = await app.RunAsync(["meter-point", "view"]);

        Assert.Equal(2, code);
        Assert.NotEmpty(console.Error.ToString());
        connection.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("table")]
    [InlineData("tsv")]
    public async Task CliSelectedMeterPointFieldsHaveTheRequestedColumnOrder(string? format)
    {
        using var httpClient = CreateHttpClient(Response);
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection, console);
        string[] outputArgs = format is null ? [] : ["-o", format];

        int code = await app.RunAsync(
            ["meter-point", "view", "--mpan", "0012345678901", "--fields", "gsp,mpan", .. outputArgs]);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());

        if (format == "tsv")
        {
            Assert.Equal("_A\t0012345678901" + Environment.NewLine, console.Output.ToString());
        }
        else
        {
            string[][] expected =
            [
                ["GSP GROUP", "MPAN"],
                ["_A", "0012345678901"]
            ];
            Assert.Equal(expected, console.GetTableRows());
        }
    }

    [Fact]
    public async Task CliDoesNotTreatAnMprnAsAnMpan()
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, console);

        int code = await app.RunAsync(["meter-point", "view", "--mprn", "0012345678"]);

        Assert.Equal(2, code);
        Assert.NotEmpty(console.Error.ToString());
        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CliHelpDescribesElectricityWithoutLookingUpAMeter()
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, console);

        int code = await app.RunAsync(["meter-point", "view", "--help"]);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());
        Assert.Contains("electricity", console.Output.ToString());
        Assert.Contains("--mpan", console.Output.ToString());
        Assert.Contains("--fields", console.Output.ToString());
        Assert.Contains("mpan, gsp, profile_class", console.Output.ToString());
        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CliPreservesMissingMpanLookupErrors()
    {
        const string response = """{"detail":"Not found."}""";
        using var httpClient = CreateHttpClient(response, HttpStatusCode.NotFound);
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection, console);

        int code = await app.RunAsync(["meter-point", "view", "--mpan", "0012345678901"]);

        Assert.Equal(1, code);
        Assert.Empty(console.Output.ToString());
        Assert.Contains("404", console.Error.ToString());
        Assert.Contains(response, console.Error.ToString());
    }

    private static HttpClient CreateHttpClient(string response, HttpStatusCode statusCode = HttpStatusCode.OK)
    {
        return new(new StubHttpMessageHandler((request, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(response, statusCode))));
    }
}
