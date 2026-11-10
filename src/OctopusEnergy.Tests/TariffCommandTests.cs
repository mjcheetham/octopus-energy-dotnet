using System.Globalization;
using System.Net;
using System.Text.Json;
using Moq;
using Mjcheetham.OctopusEnergy.Cli;

namespace Mjcheetham.OctopusEnergy.Tests;

[Collection(nameof(CliConsoleCollection))]
public sealed class TariffCommandTests
{
    private const string ProductCode = "TEST-PRODUCT";
    private const string TariffCode = "TEST-TARIFF";

    [Theory]
    [InlineData("elec", "electricity", "E-1R-TEST-PRODUCT-A")]
    [InlineData("gas", "gas", "G-1R-TEST-PRODUCT-B")]
    public async Task SingleTariffCodeInfersTheProduct(string command, string fuel, string tariffCode)
    {
        Uri? requestedUri = null;
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<TariffRate>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .Callback((Uri uri, CancellationToken ct) => requestedUri = uri)
            .ReturnsAsync(new ApiPage<TariffRate> { Count = 1, Results = [CreateRate()] });
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["tariff", command, tariffCode, "-o", "tsv", "--fields", "value_inc_vat"]);

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal("10.5" + Environment.NewLine, stdio.Output.ToString());
        Assert.NotNull(requestedUri);
        var absolute = new Uri(new Uri("https://api.octopus.energy/v1/"), requestedUri);
        Assert.Equal($"/v1/products/{ProductCode}/{fuel}-tariffs/{tariffCode}/standard-unit-rates/", absolute.AbsolutePath);
    }

    [Theory]
    [InlineData("CUSTOM-TARIFF")]
    [InlineData("E-1R-OTHER-PRODUCT-A")]
    public async Task ExplicitProductTakesPrecedenceOverInference(string tariffCode)
    {
        Uri? requestedUri = null;
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<TariffRate>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .Callback((Uri uri, CancellationToken ct) => requestedUri = uri)
            .ReturnsAsync(new ApiPage<TariffRate> { Count = 0, Results = [] });
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["tariff", "elec", tariffCode, "--product", ProductCode]);
        using var json = JsonDocument.Parse(stdio.Output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal(0, json.RootElement.GetArrayLength());
        Assert.NotNull(requestedUri);
        var absolute = new Uri(new Uri("https://api.octopus.energy/v1/"), requestedUri);
        Assert.Equal($"/v1/products/{ProductCode}/electricity-tariffs/{tariffCode}/standard-unit-rates/", absolute.AbsolutePath);
    }

    [Theory]
    [InlineData("electricity")]
    [InlineData("elec")]
    [InlineData("gas")]
    public async Task UnrecognisedTariffCodesRequireExplicitProduct(string fuel)
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["tariff", fuel, TariffCode]);

        Assert.Equal(2, code);
        Assert.Empty(stdio.Output.ToString());
        Assert.Contains("--product", stdio.Error.ToString());
        connection.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("electricity", "standard", "standard-unit-rates", "p/kWh")]
    [InlineData("electricity", "day", "day-unit-rates", "p/kWh")]
    [InlineData("electricity", "night", "night-unit-rates", "p/kWh")]
    [InlineData("electricity", "ev-device-peak", "ev-device-peak-unit-rates", "p/kWh")]
    [InlineData("electricity", "ev-device-off-peak", "ev-device-off-peak-unit-rates", "p/kWh")]
    [InlineData("electricity", "standing", "standing-charges", "p/day")]
    [InlineData("gas", "standard", "standard-unit-rates", "p/kWh")]
    [InlineData("gas", "standing", "standing-charges", "p/day")]
    public async Task SelectsTheExpectedEndpointAndUnit(string fuel, string type, string endpoint, string unit)
    {
        Uri? requestedUri = null;
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<TariffRate>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .Callback((Uri uri, CancellationToken ct) => requestedUri = uri)
            .ReturnsAsync(new ApiPage<TariffRate> { Count = 1, Results = [CreateRate()] });
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(
            ["tariff", fuel, TariffCode, "--product", ProductCode, "--type", type,
                "--fields", "value_inc_vat,unit", "-o", "tsv"]);

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.NotNull(requestedUri);
        var absoluteUri = new Uri(new Uri("https://api.octopus.energy/v1/"), requestedUri);
        Assert.Equal($"/v1/products/{ProductCode}/{fuel}-tariffs/{TariffCode}/{endpoint}/", absoluteUri.AbsolutePath);
        Assert.Equal($"10.5\t{unit}{Environment.NewLine}", stdio.Output.ToString());
    }

    [Theory]
    [InlineData("electricity")]
    [InlineData("elec")]
    public async Task DefaultsTo100StandardRatesWithoutFetchingAnotherPage(string fuel)
    {
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<TariffRate>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiPage<TariffRate>
            {
                Count = 200,
                Next = new Uri("?page=2", UriKind.Relative),
                Results = Enumerable.Range(0, 100).Select(index => CreateRate(index, index)).ToArray()
            });
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["tariff", fuel, TariffCode, "--product", ProductCode]);
        using var json = JsonDocument.Parse(stdio.Output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal(100, json.RootElement.GetArrayLength());
        connection.Verify(value => value.Get<ApiPage<TariffRate>>(
            It.Is<Uri>(uri => uri.OriginalString.Contains("/electricity-tariffs/")
                && uri.OriginalString.Contains("/standard-unit-rates/")),
            It.IsAny<CancellationToken>()), Times.Once);
        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task LimitFetchesOnlyEnoughPages()
    {
        var connection = CreateConnection();
        connection.SetupSequence(value => value.Get<ApiPage<TariffRate>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiPage<TariffRate>
            {
                Count = 3,
                Next = new Uri("?page=2", UriKind.Relative),
                Results = [CreateRate(20m, 21m)]
            })
            .ReturnsAsync(new ApiPage<TariffRate>
            {
                Count = 3,
                Next = new Uri("?page=3", UriKind.Relative),
                Results = [CreateRate(10m, 10.5m)]
            });
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["tariff", "gas", TariffCode, "--product", ProductCode, "-L", "2"]);
        using var json = JsonDocument.Parse(stdio.Output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal(2, json.RootElement.GetArrayLength());
        Assert.Equal(21m, json.RootElement[0].GetProperty("value_inc_vat").GetDecimal());
        Assert.Equal(10.5m, json.RootElement[1].GetProperty("value_inc_vat").GetDecimal());
        connection.Verify(value => value.Get<ApiPage<TariffRate>>(
            It.IsAny<Uri>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task AllPassesDateFiltersAndFollowsTheServerNextLink()
    {
        var uris = new List<Uri>();
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<TariffRate>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .Returns((Uri uri, CancellationToken ct) =>
            {
                uris.Add(uri);
                return Task.FromResult(new ApiPage<TariffRate>
                {
                    Count = 2,
                    Next = uris.Count == 1 ? new Uri("?page=3", UriKind.Relative) : null,
                    Results = [CreateRate()]
                });
            });
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(
            ["tariff", "gas", TariffCode, "--product", ProductCode, "--type", "standing", "--all",
                "--from", "2026-10-25T01:30:00+01:00", "--to", "2026-10-25T02:00:00Z"]);
        using var json = JsonDocument.Parse(stdio.Output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal(2, json.RootElement.GetArrayLength());
        Assert.Equal(2, uris.Count);
        var query = uris[0].Query.TrimStart('?').Split('&')
            .Select(parameter => parameter.Split('=', 2))
            .ToDictionary(parameter => parameter[0], parameter => Uri.UnescapeDataString(parameter[1]));
        Assert.Equal("2026-10-25T01:30:00.0000000+01:00", query["period_from"]);
        Assert.Equal("2026-10-25T02:00:00.0000000+00:00", query["period_to"]);
        Assert.Equal("1500", query["page_size"]);
        Assert.Contains("/standing-charges/", uris[0].AbsolutePath);
        Assert.Equal("?page=3", uris[1].Query);
    }

    [Theory]
    [InlineData("json")]
    [InlineData("table")]
    [InlineData("tsv")]
    public async Task OutputPreservesPreciseVatValuesAndValidity(string format)
    {
        var rate = CreateRate(-0.1234567890123456789m, -0.1296296284629629628m);
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<TariffRate>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiPage<TariffRate> { Count = 1, Results = [rate] });
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);
        var originalCulture = CultureInfo.CurrentCulture;
        int code;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            code = await app.RunAsync(["tariff", "electricity", TariffCode, "--product", ProductCode, "-o", format]);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        if (format == "json")
        {
            using var json = JsonDocument.Parse(stdio.Output.ToString());
            Assert.Equal(1, json.RootElement.GetArrayLength());
            var value = json.RootElement[0];
            Assert.Equal(rate.ValueExcVat, value.GetProperty("value_exc_vat").GetDecimal());
            Assert.Equal(rate.ValueIncVat, value.GetProperty("value_inc_vat").GetDecimal());
            Assert.Equal(rate.ValidFrom, value.GetProperty("valid_from").GetDateTimeOffset());
            Assert.Equal(JsonValueKind.Null, value.GetProperty("valid_to").ValueKind);
            Assert.Equal(JsonValueKind.Null, value.GetProperty("payment_method").ValueKind);
        }
        else if (format == "tsv")
        {
            Assert.Equal("2026-10-25T01:30:00.0000000+01:00\t\t-0.1234567890123456789\t" +
                "-0.1296296284629629628\tp/kWh" + Environment.NewLine, stdio.Output.ToString());
        }
        else
        {
            string[][] expected =
            [
                ["FROM", "TO", "EX VAT", "INC VAT", "UNIT"],
                ["2026-10-25T01:30:00.0000000+01:00", "-", "-0.1234567890123456789", "-0.1296296284629629628", "p/kWh"]
            ];
            Assert.Equal(expected, stdio.GetTableRows());
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("table")]
    [InlineData("tsv")]
    public async Task SelectedFieldsPreserveNullableValuesAndPaymentLabels(string? format)
    {
        var rate = new TariffRate
        {
            ValueExcVat = 10m,
            ValueIncVat = 10.5m,
            ValidFrom = null,
            ValidTo = null,
            PaymentMethod = "[unknown]"
        };
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<TariffRate>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiPage<TariffRate> { Count = 1, Results = [rate] });
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);
        string[] outputArgs = format is null ? [] : ["-o", format];

        int code = await app.RunAsync(
            ["tariff", "gas", TariffCode, "--product", ProductCode, "--type", "standing",
                "--fields", "payment_method,value_inc_vat,valid_from,unit", .. outputArgs]);

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        if (format == "tsv")
        {
            Assert.Equal("[unknown]\t10.5\t\tp/day" + Environment.NewLine, stdio.Output.ToString());
        }
        else
        {
            string[][] expected =
            [
                ["PAYMENT METHOD", "INC VAT", "FROM", "UNIT"],
                ["[unknown]", "10.5", "-", "p/day"]
            ];
            Assert.Equal(expected, stdio.GetTableRows());
        }
    }

    [Theory]
    [InlineData("json")]
    [InlineData("table")]
    [InlineData("tsv")]
    public async Task EmptyResultsRespectTheOutputFormat(string format)
    {
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<TariffRate>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiPage<TariffRate> { Count = 0, Results = [] });
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["tariff", "gas", TariffCode, "--product", ProductCode, "-o", format]);

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        if (format == "json")
        {
            using var json = JsonDocument.Parse(stdio.Output.ToString());
            Assert.Equal(0, json.RootElement.GetArrayLength());
        }
        else if (format == "tsv")
        {
            Assert.Empty(stdio.Output.ToString());
        }
        else
        {
            Assert.Equal(["FROM", "TO", "EX VAT", "INC VAT", "UNIT"], Assert.Single(stdio.GetTableRows()));
        }
    }

    [Theory]
    [InlineData("tariff electricity")]
    [InlineData("tariff electricity P T")]
    [InlineData("tariff elec P T")]
    [InlineData("tariff gas P T")]
    [InlineData("tariff electricity P T --product OTHER")]
    [InlineData("tariff electricity E-1R-TEST-PRODUCT-A EXTRA")]
    [InlineData("tariff gas T --product P --type day")]
    [InlineData("tariff electricity T --product P --type unknown")]
    [InlineData("tariff electricity T --product P --limit 0")]
    [InlineData("tariff electricity T --product P --limit invalid")]
    [InlineData("tariff electricity T --product P --all --limit 2")]
    [InlineData("tariff electricity T --product P --to 2026-11-01")]
    [InlineData("tariff electricity T --product P --from invalid")]
    [InlineData("tariff electricity T --product P --from 2026-11-01 --to 2026-10-01")]
    [InlineData("tariff electricity T --product P --fields unknown")]
    [InlineData("tariff electricity T --product P --output json --fields unit")]
    public async Task InvalidInputFailsBeforeRequesting(string arguments)
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal(2, code);
        Assert.Empty(stdio.Output.ToString());
        Assert.NotEmpty(stdio.Error.ToString());
        connection.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("tariff --help")]
    [InlineData("tariff electricity --help")]
    [InlineData("tariff gas --help")]
    public async Task HelpDoesNotRequireCredentials(string arguments)
    {
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(stdio);

        int code = await app.RunAsync(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal(0, code);
        Assert.Contains("tariff", stdio.Output.ToString());
        Assert.Empty(stdio.Error.ToString());
    }

    [Fact]
    public async Task ApiErrorsRemainOnStderr()
    {
        const string response = """{"detail":"Tariff not found."}""";
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<TariffRate>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(HttpStatusCode.NotFound,
                new Uri("https://api.octopus.energy/v1/products/P/electricity-tariffs/T/standard-unit-rates/"), response));
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["tariff", "electricity", TariffCode, "--product", ProductCode]);

        Assert.Equal(1, code);
        Assert.Empty(stdio.Output.ToString());
        Assert.Contains("404", stdio.Error.ToString());
        Assert.Contains(response, stdio.Error.ToString());
    }

    [Fact]
    public async Task CancellationPreservesTheExitCode()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["tariff", "gas", TariffCode, "--product", ProductCode], cts.Token);

        Assert.Equal(130, code);
        Assert.Empty(stdio.Output.ToString());
        Assert.Contains("cancelled", stdio.Error.ToString());
        connection.VerifyNoOtherCalls();
    }

    private static Mock<IConnection> CreateConnection()
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.SetupGet(value => value.BaseAddress).Returns(new Uri("https://api.octopus.energy/v1/"));
        return connection;
    }

    private static TariffRate CreateRate(decimal excVat = 10m, decimal incVat = 10.5m) => new()
    {
        ValueExcVat = excVat,
        ValueIncVat = incVat,
        ValidFrom = new DateTimeOffset(2026, 10, 25, 1, 30, 0, TimeSpan.FromHours(1)),
        ValidTo = null,
        PaymentMethod = null
    };
}
