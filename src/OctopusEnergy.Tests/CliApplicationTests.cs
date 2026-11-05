using System.Globalization;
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
            ["usage", "electricity", "1234567890123", "--serial", "METER123"]);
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
            ["usage", "gas", "1234567890", "--serial", "GAS123", "--limit", "2", "-o", "json"]);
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
                "--from", "2026-10-01", "--to", "2026-11-01", "--group-by", "day", "--oldest-first", "--output", "table"]);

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
    [InlineData("--output")]
    [InlineData("-o")]
    public async Task UsageTsvContainsOnlyInvariantDataRows(string option)
    {
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<ConsumptionReading>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiPage<ConsumptionReading>
            {
                Count = 1,
                Results =
                [
                    new ConsumptionReading
                    {
                        Consumption = 0.1234567890123456789m,
                        IntervalStart = new DateTimeOffset(2026, 10, 25, 1, 30, 0, TimeSpan.FromHours(1)),
                        IntervalEnd = new DateTimeOffset(2026, 10, 25, 1, 0, 0, TimeSpan.Zero)
                    }
                ]
            });
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection.Object);
        var originalCulture = CultureInfo.CurrentCulture;
        int code;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            code = await app.RunAsync(
                ["usage", "electricity", "1234567890123", "--serial", "METER123", option, "tsv"]);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());
        Assert.Equal("2026-10-25T01:30:00.0000000+01:00\t2026-10-25T01:00:00.0000000+00:00\t" +
            "0.1234567890123456789" + Environment.NewLine, console.Output.ToString());
    }

    [Fact]
    public async Task EmptyUsageTsvHasNoHeadersOrMessages()
    {
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<ConsumptionReading>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiPage<ConsumptionReading> { Count = 0, Results = [] });
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection.Object);

        int code = await app.RunAsync(
            ["usage", "gas", "1234567890", "--serial", "GAS123", "--output", "tsv"]);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());
        Assert.Empty(console.Output.ToString());
    }

    [Theory]
    [InlineData("usage", "--output", "xml")]
    [InlineData("account", "--output", "xml")]
    [InlineData("meter-point", "--output", "xml")]
    [InlineData("usage", "--output", "1")]
    [InlineData("usage", "--json", null)]
    [InlineData("account", "--json", null)]
    [InlineData("meter-point", "--json", null)]
    public async Task UnsupportedOutputOptionsFailBeforeRequesting(string command, string option, string? value)
    {
        string[] commandArgs = command switch
        {
            "account" => ["account", "view", "A-12345678"],
            "meter-point" => ["meter-point", "view", "--mpan", "0012345678901"],
            _ => ["usage", "electricity", "1234567890123", "--serial", "METER123"]
        };
        string[] outputArgs = value is null ? [option] : [option, value];
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection.Object);

        int code = await app.RunAsync(commandArgs.Concat(outputArgs).ToArray());

        Assert.Equal(2, code);
        Assert.Empty(console.Output.ToString());
        Assert.NotEmpty(console.Error.ToString());
        connection.VerifyNoOtherCalls();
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
