using System.Globalization;
using System.Text.Json;
using Moq;
using Mjcheetham.OctopusEnergy.Cli;

namespace Mjcheetham.OctopusEnergy.Tests;

[Collection(nameof(CliConsoleCollection))]
public sealed class CliApplicationTests
{
    [Theory]
    [InlineData(null, "json", "json")]
    [InlineData(null, "tsv", "tsv")]
    [InlineData(null, "table", "table")]
    [InlineData(null, null, "json")]
    [InlineData("", null, "json")]
    [InlineData(" \t ", null, "json")]
    [InlineData("JSON", null, "json")]
    [InlineData("table", null, "table")]
    [InlineData("TsV", null, "tsv")]
    [InlineData(" TaBlE ", null, "table")]
    [InlineData("table", "json", "json")]
    [InlineData("invalid", "tsv", "tsv")]
    public async Task InjectedOutputUsesRequestedFormatBeforeEnvironmentDefault(
        string? defaultFormat, string? requestedFormat, string format)
    {
        using var environment = new OutputEnvironment(defaultFormat);
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ElectricityMeterPointDetails>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ElectricityMeterPointDetails { Mpan = "0012345678901", Gsp = "_A", ProfileClass = 1 });
        using var console = new ConsoleCapture();
        console.Out.Profile.Width = format == "table" ? 160 : 8;
        using var app = new CliApplication(connection.Object, console);
        string[] outputArgs = requestedFormat is null ? [] : ["-o", requestedFormat];

        int code = await app.RunAsync(
            ["meter-point", "view", "--mpan", "0012345678901", .. outputArgs]);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());
        string text = console.Output.ToString();

        switch (format)
        {
            case "json":
                using (var json = JsonDocument.Parse(text))
                {
                    Assert.Equal("0012345678901", json.RootElement.GetProperty("mpan").GetString());
                    Assert.Equal("_A", json.RootElement.GetProperty("gsp").GetString());
                }
                break;
            case "tsv":
                Assert.Equal("0012345678901\t_A\t1" + Environment.NewLine, text);
                break;
            case "table":
                Assert.Contains("MPAN", text);
                Assert.Contains("0012345678901", text);
                break;
        }
    }

    [Theory]
    [InlineData("json")]
    [InlineData("tsv")]
    [InlineData("invalid")]
    public async Task SelectedFieldsOverrideTheEnvironmentDefault(string defaultFormat)
    {
        using var environment = new OutputEnvironment(defaultFormat);
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ElectricityMeterPointDetails>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ElectricityMeterPointDetails { Mpan = "0012345678901", Gsp = "_A", ProfileClass = 1 });
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, console);

        int code = await app.RunAsync(
            ["meter-point", "view", "--mpan", "0012345678901", "--fields", "mpan"]);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());
        string[][] expected = [["MPAN"], ["0012345678901"]];
        Assert.Equal(expected, console.GetTableRows());
    }

    [Theory]
    [InlineData("xml")]
    [InlineData("0")]
    [InlineData("json,table")]
    public async Task InvalidOutputEnvironmentFailsBeforeRequesting(string defaultFormat)
    {
        using var environment = new OutputEnvironment(defaultFormat);
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, console);

        int code = await app.RunAsync(["meter-point", "view", "--mpan", "0012345678901"]);

        Assert.Equal(2, code);
        Assert.Empty(console.Output.ToString());
        Assert.Contains("OCTOPUS_OUTPUT", console.Error.ToString());
        Assert.Contains("json, table, or tsv", console.Error.ToString());
        connection.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("meter-point view --help")]
    public async Task InjectedOutputReceivesHelpWithoutCredentials(string arguments)
    {
        using var environment = new OutputEnvironment("invalid");
        using var console = new ConsoleCapture();
        using var app = new CliApplication(console);

        int code = await app.RunAsync(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal(0, code);
        Assert.Contains("Usage:", console.Output.ToString());
        Assert.Empty(console.Error.ToString());
    }

    [Theory]
    [InlineData("--unknown", null)]
    [InlineData("--limit", "0")]
    public async Task InjectedErrorReceivesParseAndExecutionErrors(string option, string? value)
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, console);
        string[] commandArgs = ["usage", "electricity", "1234567890123", "--serial", "METER123"];
        string[] optionArgs = value is null ? [option] : [option, value];

        int code = await app.RunAsync(commandArgs.Concat(optionArgs).ToArray());

        Assert.Equal(2, code);
        Assert.Empty(console.Output.ToString());
        Assert.NotEmpty(console.Error.ToString());
        connection.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("table")]
    [InlineData("invalid")]
    public async Task InjectedOutputPreservesTheRawApiResponse(string defaultFormat)
    {
        using var environment = new OutputEnvironment(defaultFormat);
        const string response = "[red]plain text, not markup[/]\t012345678901234567890123456789\n";
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.Setup(value => value.Send(HttpMethod.Get, It.IsAny<Uri>(), null,
            It.IsAny<IReadOnlyDictionary<string, string>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);
        using var console = new ConsoleCapture();
        console.Out.Profile.Width = 8;
        using var app = new CliApplication(connection.Object, console);

        int code = await app.RunAsync(["api", "products/"]);

        Assert.Equal(0, code);
        Assert.Equal(response, console.Output.ToString());
        Assert.Empty(console.Error.ToString());
    }

    [Theory]
    [InlineData("electricity")]
    [InlineData("elec")]
    public async Task UsageDefaultsTo100WithoutFetchingAnotherPage(string fuel)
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

        using var app = new CliApplication(connection.Object, console);
        var code = await app.RunAsync(
            ["usage", fuel, "1234567890123", "--serial", "METER123"]);
        using var json = JsonDocument.Parse(output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(error.ToString());
        Assert.Equal(100, json.RootElement.GetArrayLength());
        connection.Verify(value => value.Get<ApiPage<ConsumptionReading>>(
            It.Is<Uri>(uri => uri.OriginalString.Contains("electricity-meter-points/1234567890123/")
                && uri.OriginalString.Contains("page_size=100")),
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

        using var app = new CliApplication(connection.Object, console);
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

        using var app = new CliApplication(connection.Object, console);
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
        using var app = new CliApplication(connection.Object, console);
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
        using var app = new CliApplication(connection.Object, console);

        int code = await app.RunAsync(
            ["usage", "gas", "1234567890", "--serial", "GAS123", "--output", "tsv"]);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());
        Assert.Empty(console.Output.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("table")]
    [InlineData("tsv")]
    public async Task SelectedUsageFieldsFollowTheRequestedColumnOrder(string? format)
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
        using var app = new CliApplication(connection.Object, console);
        string[] outputArgs = format is null ? [] : ["-o", format];

        int code = await app.RunAsync(
            ["usage", "electricity", "1234567890123", "--serial", "METER123",
                "--fields", "consumption, interval_start", ..outputArgs]);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());

        if (format == "tsv")
        {
            Assert.Equal("0.1234567890123456789\t2026-10-25T01:30:00.0000000+01:00" +
                Environment.NewLine, console.Output.ToString());
        }
        else
        {
            string[][] expected =
            [
                ["CONSUMPTION (kWh)", "START"],
                ["0.1234567890123456789", "2026-10-25T01:30:00.0000000+01:00"]
            ];
            Assert.Equal(expected, console.GetTableRows());
        }
    }

    [Theory]
    [InlineData("table")]
    [InlineData("tsv")]
    public async Task SelectedUsageFieldsHandleEmptyResults(string format)
    {
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<ConsumptionReading>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiPage<ConsumptionReading> { Count = 0, Results = [] });
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, console);

        int code = await app.RunAsync(
            ["usage", "gas", "1234567890", "--serial", "GAS123",
                "-o", format, "--fields", "consumption"]);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());
        if (format == "tsv")
        {
            Assert.Empty(console.Output.ToString());
        }
        else
        {
            Assert.Equal(["CONSUMPTION (API units)"], Assert.Single(console.GetTableRows()));
        }
    }

    [Theory]
    [InlineData("usage", "unknown", "tsv")]
    [InlineData("account", "unknown", "table")]
    [InlineData("meter-point", "unknown", "tsv")]
    [InlineData("meter-point", "mpan", "json")]
    [InlineData("meter-point", "", "tsv")]
    [InlineData("meter-point", null, "tsv")]
    [InlineData("meter-point", "mpan,,gsp", "tsv")]
    [InlineData("meter-point", "mpan", "xml")]
    [InlineData("api", "mpan", "table")]
    public async Task InvalidFieldSelectionFailsBeforeRequesting(string command, string? fields, string? format)
    {
        string[] commandArgs = command switch
        {
            "account" => ["account", "view", "A-12345678"],
            "meter-point" => ["meter-point", "view", "--mpan", "0012345678901"],
            "api" => ["api", "products/"],
            _ => ["usage", "electricity", "1234567890123", "--serial", "METER123"]
        };
        string[] fieldArgs = fields is null ? ["--fields"] : ["--fields", fields];
        string[] outputArgs = format is null ? [] : ["-o", format];
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, console);

        int code = await app.RunAsync(
            commandArgs.Concat(fieldArgs).Concat(outputArgs).ToArray());

        Assert.Equal(2, code);
        Assert.Empty(console.Output.ToString());
        Assert.NotEmpty(console.Error.ToString());
        connection.VerifyNoOtherCalls();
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
        using var app = new CliApplication(connection.Object, console);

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

        using var app = new CliApplication(connection.Object, console);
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

        using var app = new CliApplication(connection.Object, console);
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

        using var app = new CliApplication(connection.Object, console);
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

        using var app = new CliApplication(console);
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
        using var app = new CliApplication(connection.Object, console);

        Assert.Equal(0, await app.RunAsync(["api", "products/"]));
        Assert.Equal(0, await app.RunAsync(["api", "graphql/"]));

        connection.Verify(value => value.Send(HttpMethod.Get, It.IsAny<Uri>(), null,
            It.IsAny<IReadOnlyDictionary<string, string>?>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task DisposedApplicationRejectsFurtherCommands()
    {
        using var console = new ConsoleCapture();
        using var app = new CliApplication(new Mock<IConnection>(MockBehavior.Strict).Object, console);
        app.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => app.RunAsync(["--help"]));
    }

    private sealed class OutputEnvironment : IDisposable
    {
        private readonly string? _originalValue = Environment.GetEnvironmentVariable("OCTOPUS_OUTPUT");

        public OutputEnvironment(string? value) => Environment.SetEnvironmentVariable("OCTOPUS_OUTPUT", value);

        public void Dispose() => Environment.SetEnvironmentVariable("OCTOPUS_OUTPUT", _originalValue);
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
