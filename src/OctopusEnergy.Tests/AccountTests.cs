using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Moq;
using Mjcheetham.OctopusEnergy.Cli;

namespace Mjcheetham.OctopusEnergy.Tests;

[Collection(nameof(CliConsoleCollection))]
public sealed class AccountTests
{
    private const string AccountResponse = """
        {
          "number": "A-12345678",
          "properties": [
            {
              "id": 101,
              "moved_in_at": "2020-11-30T00:00:00Z",
              "moved_out_at": null,
              "address_line_1": "1 Test Street",
              "address_line_2": "",
              "address_line_3": null,
              "town": "Test Town",
              "county": "",
              "postcode": "AB1 2CD",
              "electricity_meter_points": [
                {
                  "mpan": "0012345678901",
                  "profile_class": 1,
                  "is_export": false,
                  "meters": [
                    {"serial_number": "OLD123", "registers": [{"identifier": "1"}]},
                    {"serial_number": "000123"}
                  ]
                },
                {
                  "mpan": "0012345678902",
                  "is_export": true,
                  "meters": [{"serial_number": "000123"}]
                }
              ],
              "gas_meter_points": [
                {"mprn": "0012345678", "meters": [{"serial_number": "GAS123"}]},
                {"mprn": "0012345679", "meters": []}
              ]
            },
            {
              "id": 102,
              "moved_in_at": "2018-05-01T00:00:00+0100",
              "moved_out_at": "2019-05-01T00:00:00+01:00",
              "address_line_1": "2 Former Road",
              "electricity_meter_points": [],
              "gas_meter_points": [
                {"mprn": "0012345680", "meters": [{"serial_number": "FORMERGAS"}]}
              ]
            }
          ]
        }
        """;

    [Theory]
    [InlineData("1 Test Street", "Flat 2", "Building 3", "Test Town", "Test County", "AB1 2CD",
        "1 Test Street, Flat 2, Building 3, Test Town, Test County, AB1 2CD")]
    [InlineData(null, "", " \t", "Test Town", null, "AB1 2CD", "Test Town, AB1 2CD")]
    [InlineData(null, "", " \t", null, "", null, "")]
    public void FormatsAddressFromNonBlankPartsInOrder(
        string? addressLine1, string? addressLine2, string? addressLine3,
        string? town, string? county, string? postcode, string expectedAddress)
    {
        var property = new AccountProperty
        {
            Id = 101,
            AddressLine1 = addressLine1,
            AddressLine2 = addressLine2,
            AddressLine3 = addressLine3,
            Town = town,
            County = county,
            Postcode = postcode,
            ElectricityMeterPoints = [],
            GasMeterPoints = []
        };

        Assert.Equal(expectedAddress, property.GetAddress());
    }

    [Theory]
    [InlineData("A-12345678", "accounts/A-12345678/")]
    [InlineData("a-abcdef12", "accounts/A-ABCDEF12/")]
    [InlineData("a-AbCdEf12", "accounts/A-ABCDEF12/")]
    [InlineData("A/123 ?#+%", "accounts/A%2F123%20%3F%23%2B%25/")]
    public async Task UsesInjectedConnectionWithAnEscapedAccountNumberAndCancellationToken(
        string accountNumber, string expectedEndpoint)
    {
        using var cts = new CancellationTokenSource();
        var ct = cts.Token;
        var endpoint = new Uri(expectedEndpoint, UriKind.Relative);
        var account = new Account { Number = accountNumber, Properties = [] };
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.Setup(value => value.Get<Account>(endpoint, ct)).ReturnsAsync(account);
        IOctopusClient client = new OctopusClient(connection.Object);

        var result = await client.Accounts.Get(accountNumber, ct);

        Assert.Same(account, result);
        connection.Verify(value => value.Get<Account>(endpoint, ct), Times.Once);
        connection.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(".")]
    [InlineData("..")]
    public async Task RejectsInvalidAccountNumbersBeforeRequesting(string? accountNumber)
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        var client = new OctopusClient(connection.Object);

        await Assert.ThrowsAnyAsync<ArgumentException>(() => client.Accounts.Get(accountNumber!));

        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task HonorsCancellationBeforeRequestingAnAccount()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        var client = new OctopusClient(connection.Object);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.Accounts.Get("A-12345678", cts.Token));

        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DeserializesPropertiesImportExportAndAllMeterSerialsWithoutReflection()
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://api.octopus.energy/v1/accounts/A-12345678/", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(AccountResponse));
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        Account account = await client.Accounts.Get("A-12345678");

        Assert.Equal("A-12345678", account.Number);
        Assert.Equal(2, account.Properties.Count);
        AccountProperty property = account.Properties[0];
        Assert.Equal(101, property.Id);
        Assert.Equal("1 Test Street", property.AddressLine1);
        Assert.Null(property.AddressLine3);
        Assert.Equal("AB1 2CD", property.Postcode);
        Assert.Null(property.MovedOutAt);
        Assert.Equal("0012345678901", property.ElectricityMeterPoints[0].Mpan);
        Assert.False(property.ElectricityMeterPoints[0].IsExport);
        Assert.Equal(["OLD123", "000123"],
            property.ElectricityMeterPoints[0].Meters.Select(meter => meter.SerialNumber));
        Assert.True(property.ElectricityMeterPoints[1].IsExport);
        Assert.Equal("0012345678", property.GasMeterPoints[0].Mprn);
        Assert.Equal("GAS123", Assert.Single(property.GasMeterPoints[0].Meters).SerialNumber);
        Assert.Empty(property.GasMeterPoints[1].Meters);
        Assert.Equal(TimeSpan.FromHours(1), account.Properties[1].MovedInAt!.Value.Offset);
        Assert.NotNull(account.Properties[1].MovedOutAt);
        Assert.Equal("FORMERGAS", Assert.Single(account.Properties[1].GasMeterPoints[0].Meters).SerialNumber);
    }

    [Theory]
    [InlineData("""{"properties":[]}""")]
    [InlineData("""{"number":"A-12345678","properties":null}""")]
    [InlineData("""{"number":"A-12345678","properties":[{"id":101,"electricity_meter_points":[]}]}""")]
    [InlineData("""{"number":"A-12345678","properties":[{"id":101,"electricity_meter_points":[],"gas_meter_points":null}]}""")]
    public async Task RejectsInvalidAccountResponsePayloads(string response)
    {
        using var httpClient = CreateHttpClient(response);
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        var client = new OctopusClient(connection);

        await Assert.ThrowsAsync<JsonException>(() => client.Accounts.Get("A-12345678"));
    }

    [Theory]
    [InlineData("A-12345678")]
    [InlineData("a-12345678")]
    public async Task CliShowsFlatMeterRowsWithPropertyAddresses(string accountNumber)
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            Assert.Equal("https://api.octopus.energy/v1/accounts/A-12345678/", request.RequestUri!.AbsoluteUri);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(AccountResponse));
        }));
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection, console);

        int code = await app.RunAsync(["account", "view", accountNumber, "--output", "table"]);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());
        const string address = "1 Test Street, Test Town, AB1 2CD";
        string[][] expected =
        [
            ["ACCOUNT", "ADDRESS", "FUEL", "DIRECTION", "METER POINT (MPAN/MPRN)", "SERIAL"],
            ["A-12345678", address, "electricity", "import", "0012345678901", "OLD123"],
            ["A-12345678", address, "electricity", "import", "0012345678901", "000123"],
            ["A-12345678", address, "electricity", "export", "0012345678902", "000123"],
            ["A-12345678", address, "gas", "-", "0012345678", "GAS123"],
            ["A-12345678", address, "gas", "-", "0012345679", ""],
            ["A-12345678", "2 Former Road", "gas", "-", "0012345680", "FORMERGAS"]
        ];
        Assert.Equal(expected, console.GetTableRows());
    }

    [Fact]
    public async Task CliSerializesAccountDetailsAndOffsetsAsJsonWithoutReflection()
    {
        using var httpClient = CreateHttpClient();
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection, console);

        int code = await app.RunAsync(["account", "view", "A-12345678"]);
        using var json = JsonDocument.Parse(console.Output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());
        Assert.Equal("A-12345678", json.RootElement.GetProperty("number").GetString());
        var properties = json.RootElement.GetProperty("properties");
        Assert.Equal(2, properties.GetArrayLength());
        var exportPoint = properties[0].GetProperty("electricity_meter_points")[1];
        Assert.Equal("0012345678902", exportPoint.GetProperty("mpan").GetString());
        Assert.True(exportPoint.GetProperty("is_export").GetBoolean());
        Assert.Equal("000123", exportPoint.GetProperty("meters")[0].GetProperty("serial_number").GetString());
        Assert.Equal(TimeSpan.FromHours(1), properties[1].GetProperty("moved_in_at").GetDateTimeOffset().Offset);
    }

    [Fact]
    public async Task CliTsvHasOneDataRowPerMeterAndNoPropertyBanners()
    {
        using var httpClient = CreateHttpClient();
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection, console);

        int code = await app.RunAsync(["account", "view", "A-12345678", "-o", "tsv"]);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());
        Assert.Equal(string.Join(Environment.NewLine,
            "A-12345678\t1 Test Street, Test Town, AB1 2CD\telectricity\timport\t0012345678901\tOLD123",
            "A-12345678\t1 Test Street, Test Town, AB1 2CD\telectricity\timport\t0012345678901\t000123",
            "A-12345678\t1 Test Street, Test Town, AB1 2CD\telectricity\texport\t0012345678902\t000123",
            "A-12345678\t1 Test Street, Test Town, AB1 2CD\tgas\t\t0012345678\tGAS123",
            "A-12345678\t1 Test Street, Test Town, AB1 2CD\tgas\t\t0012345679\t",
            "A-12345678\t2 Former Road\tgas\t\t0012345680\tFORMERGAS") + Environment.NewLine,
            console.Output.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("table")]
    [InlineData("tsv")]
    public async Task CliSelectedAccountFieldsIncludePropertyIdsInTheRequestedOrder(string? format)
    {
        using var httpClient = CreateHttpClient();
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection, console);
        string[] outputArgs = format is null ? [] : ["-o", format];

        int code = await app.RunAsync(
            ["account", "view", "A-12345678", "--fields", "serial_number,property_id,meter_point", .. outputArgs]);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());

        if (format == "tsv")
        {
            Assert.Equal(string.Join(Environment.NewLine,
                "OLD123\t101\t0012345678901",
                "000123\t101\t0012345678901",
                "000123\t101\t0012345678902",
                "GAS123\t101\t0012345678",
                "\t101\t0012345679",
                "FORMERGAS\t102\t0012345680") + Environment.NewLine, console.Output.ToString());
        }
        else
        {
            string[][] expected =
            [
                ["SERIAL", "PROPERTY", "METER POINT (MPAN/MPRN)"],
                ["OLD123", "101", "0012345678901"],
                ["000123", "101", "0012345678901"],
                ["000123", "101", "0012345678902"],
                ["GAS123", "101", "0012345678"],
                ["", "101", "0012345679"],
                ["FORMERGAS", "102", "0012345680"]
            ];
            Assert.Equal(expected, console.GetTableRows());
        }
    }

    [Fact]
    public async Task CliTsvKeepsTextWithinItsRowAndColumn()
    {
        const string response = """
            {"number":"A-12345678","properties":[{
              "id":101,
              "electricity_meter_points":[{
                "mpan":"0012345678901",
                "is_export":false,
                "meters":[{"serial_number":"METER\tONE\r\nTWO"}]
              }],
              "gas_meter_points":[]
            }]}
            """;
        using var httpClient = CreateHttpClient(response);
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection, console);

        int code = await app.RunAsync(["account", "view", "A-12345678", "--output", "tsv"]);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());
        Assert.Equal("A-12345678\t\telectricity\timport\t0012345678901\tMETER ONE TWO" +
            Environment.NewLine, console.Output.ToString());
    }

    [Theory]
    [InlineData("""{"number":"A-12345678","properties":[]}""")]
    [InlineData("""{"number":"A-12345678","properties":[{"id":101,"electricity_meter_points":[],"gas_meter_points":[]}]}""")]
    public async Task CliTsvWithoutMeterPointsHasNoHeadersOrMessages(string response)
    {
        using var httpClient = CreateHttpClient(response);
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection, console);

        int code = await app.RunAsync(["account", "view", "A-12345678", "--output", "tsv"]);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());
        Assert.Empty(console.Output.ToString());
    }

    [Theory]
    [InlineData("""{"number":"A-12345678","properties":[]}""")]
    [InlineData("""{"number":"A-12345678","properties":[{"id":101,"electricity_meter_points":[],"gas_meter_points":[]}]}""")]
    public async Task CliTableWithoutMeterPointsHasOnlyHeaders(string response)
    {
        using var httpClient = CreateHttpClient(response);
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection, console);

        int code = await app.RunAsync(["account", "view", "A-12345678", "--output", "table"]);

        Assert.Equal(0, code);
        Assert.Empty(console.Error.ToString());
        Assert.Equal(
            ["ACCOUNT", "ADDRESS", "FUEL", "DIRECTION", "METER POINT (MPAN/MPRN)", "SERIAL"],
            Assert.Single(console.GetTableRows()));
    }

    [Fact]
    public async Task CliRequiresAnAccountNumberBeforeRequesting()
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, console);

        int code = await app.RunAsync(["account", "view"]);

        Assert.Equal(2, code);
        Assert.NotEmpty(console.Error.ToString());
        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CliPreservesAccountApiFailuresOnStderr()
    {
        const string response = """{"detail":"Account not found."}""";
        using var httpClient = CreateHttpClient(response, HttpStatusCode.NotFound);
        using var connection = new Connection(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
        using var console = new ConsoleCapture();
        using var app = new CliApplication(connection, console);

        int code = await app.RunAsync(["account", "view", "A-12345678"]);

        Assert.Equal(1, code);
        Assert.Empty(console.Output.ToString());
        Assert.Contains("404", console.Error.ToString());
        Assert.Contains(response, console.Error.ToString());
    }

    private static HttpClient CreateHttpClient(string response = AccountResponse, HttpStatusCode statusCode = HttpStatusCode.OK)
    {
        return new(new StubHttpMessageHandler((request, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(response, statusCode))));
    }
}
