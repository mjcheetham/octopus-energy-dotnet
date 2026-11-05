using System.Text.Json;
using Moq;
using Mjcheetham.OctopusEnergy.Cli;

namespace Mjcheetham.OctopusEnergy.Tests;

[Collection(nameof(CliConsoleCollection))]
public sealed class CliApplicationTests
{
    [Fact]
    public async Task UsageDefaultsTo100WithoutFetchingAnotherPage()
    {
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<ConsumptionReading>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiPage<ConsumptionReading>
            {
                Count = 200,
                Next = new Uri("?page=2", UriKind.Relative),
                Results = Enumerable.Range(0, 110).Select(CreateReading).ToArray()
            });
        using var console = new ConsoleCapture();
        var output = console.Output;
        var error = console.Error;

        using var app = new CliApplication(connection.Object);
        var code = await app.RunAsync(
            ["usage", "electricity", "1234567890123", "--serial", "METER123", "--json"]);
        using var json = JsonDocument.Parse(output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(error.ToString());
        Assert.Equal(100, json.RootElement.GetArrayLength());
        connection.Verify(value => value.Get<ApiPage<ConsumptionReading>>(
            It.Is<Uri>(uri => uri.OriginalString.Contains("page_size=100")),
            It.IsAny<CancellationToken>()), Times.Once);
        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task UsageLimitFetchesOnlyEnoughPages()
    {
        var connection = CreateConnection();
        connection.SetupSequence(value => value.Get<ApiPage<ConsumptionReading>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiPage<ConsumptionReading>
            {
                Count = 3,
                Next = new Uri("?page=2", UriKind.Relative),
                Results = [CreateReading(1)]
            })
            .ReturnsAsync(new ApiPage<ConsumptionReading>
            {
                Count = 3,
                Next = new Uri("?page=3", UriKind.Relative),
                Results = [CreateReading(2)]
            });
        using var console = new ConsoleCapture();
        var output = console.Output;
        var error = console.Error;

        using var app = new CliApplication(connection.Object);
        var code = await app.RunAsync(
            ["usage", "gas", "1234567890", "--serial", "GAS123", "--limit", "2", "--json"]);
        using var json = JsonDocument.Parse(output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(error.ToString());
        Assert.Equal(2, json.RootElement.GetArrayLength());
        connection.Verify(value => value.Get<ApiPage<ConsumptionReading>>(
            It.IsAny<Uri>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task UsageAllPassesFiltersAndPrintsReadableApiUnits()
    {
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<ConsumptionReading>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiPage<ConsumptionReading> { Count = 1, Results = [CreateReading(0)] });
        using var console = new ConsoleCapture();
        var output = console.Output;
        var error = console.Error;

        using var app = new CliApplication(connection.Object);
        var code = await app.RunAsync(
            ["usage", "gas", "1234567890", "--serial", "GAS123", "--all",
                "--from", "2026-10-01", "--to", "2026-11-01", "--group-by", "day", "--oldest-first"]);

        Assert.Equal(0, code);
        Assert.Empty(error.ToString());
        Assert.Contains("CONSUMPTION (API units)", output.ToString());
        Assert.Contains("0.123", output.ToString());
        connection.Verify(value => value.Get<ApiPage<ConsumptionReading>>(
            It.Is<Uri>(uri => uri.AbsoluteUri.Contains("gas-meter-points/1234567890/")
                && uri.Query.Contains("period_from=2026-10-01T00")
                && uri.Query.Contains("period_to=2026-11-01T00")
                && uri.Query.Contains("group_by=day")
                && uri.Query.Contains("order_by=period")),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("--limit", "0")]
    [InlineData("--limit", "not-a-number")]
    [InlineData("--group-by", "year")]
    [InlineData("--from", "not-a-date")]
    [InlineData("--to", "2026-11-01")]
    public async Task InvalidUsageFlagsFailBeforeRequesting(string option, string value)
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var console = new ConsoleCapture();
        var error = console.Error;

        using var app = new CliApplication(connection.Object);
        var code = await app.RunAsync(
            ["usage", "electricity", "1234567890123", "--serial", "METER123", option, value]);

        Assert.Equal(2, code);
        Assert.NotEmpty(error.ToString());
        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RejectsAllWithAnExplicitLimit()
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var console = new ConsoleCapture();

        using var app = new CliApplication(connection.Object);
        var code = await app.RunAsync(
            ["usage", "electricity", "123", "--serial", "METER123", "--all", "--limit", "10"]);

        Assert.Equal(2, code);
        connection.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null, "POST")]
    [InlineData("PATCH", "PATCH")]
    public async Task ApiPassesStdinHeadersAndMethodWithoutChangingTheBody(string? method, string expectedMethod)
    {
        const string body = """{"query":"example"}""";
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.Setup(value => value.Send(
            It.Is<HttpMethod>(value => value.Method == expectedMethod),
            It.Is<Uri>(value => value.OriginalString == "graphql/"),
            body,
            It.Is<IReadOnlyDictionary<string, string>?>(value => value != null && value["X-Example"] == "one"),
            It.IsAny<CancellationToken>())).ReturnsAsync("raw response");
        using var console = new ConsoleCapture(body);
        var output = console.Output;
        var error = console.Error;
        var args = new List<string> { "api", "graphql/", "--input", "-", "-H", "X-Example: one" };

        if (method is not null)
        {
            args.AddRange(["-X", method]);
        }

        using var app = new CliApplication(connection.Object);
        var code = await app.RunAsync(args.ToArray());

        Assert.Equal(0, code);
        Assert.Empty(error.ToString());
        Assert.Equal("raw response" + Environment.NewLine, output.ToString());
        connection.VerifyAll();
    }

    [Fact]
    public async Task HelpDoesNotRequireAConnectionOrCredentials()
    {
        using var console = new ConsoleCapture();
        var output = console.Output;
        var error = console.Error;

        using var app = new CliApplication();
        var code = await app.RunAsync(["--help"]);

        Assert.Equal(0, code);
        Assert.Empty(error.ToString());
        Assert.Contains("account", output.ToString());
        Assert.Contains("meter-point", output.ToString());
        Assert.Contains("usage", output.ToString());
        Assert.Contains("api", output.ToString());
    }

    [Fact]
    public async Task CanRunMultipleCommandsBeforeDisposal()
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.Setup(value => value.Send(HttpMethod.Get, It.IsAny<Uri>(), null,
            It.IsAny<IReadOnlyDictionary<string, string>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("");
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection.Object);

        Assert.Equal(0, await app.RunAsync(["api", "products/"]));
        Assert.Equal(0, await app.RunAsync(["api", "graphql/"]));

        connection.Verify(value => value.Send(HttpMethod.Get, It.IsAny<Uri>(), null,
            It.IsAny<IReadOnlyDictionary<string, string>?>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task DisposedApplicationRejectsFurtherCommands()
    {
        using var app = new CliApplication(new Mock<IConnection>(MockBehavior.Strict).Object);
        app.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => app.RunAsync(["--help"]));
    }

    private static Mock<IConnection> CreateConnection()
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.SetupGet(value => value.BaseAddress).Returns(new Uri("https://api.octopus.energy/v1/"));
        return connection;
    }

    private static ConsumptionReading CreateReading(int index)
    {
        return new ConsumptionReading
        {
            Consumption = 0.123m + index,
            IntervalStart = DateTimeOffset.UnixEpoch.AddMinutes(index * 30),
            IntervalEnd = DateTimeOffset.UnixEpoch.AddMinutes((index + 1) * 30)
        };
    }
}
