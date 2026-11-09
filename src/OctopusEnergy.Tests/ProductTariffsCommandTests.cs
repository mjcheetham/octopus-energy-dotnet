using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Moq;
using Mjcheetham.OctopusEnergy.Cli;

namespace Mjcheetham.OctopusEnergy.Tests;

[Collection(nameof(CliConsoleCollection))]
public sealed class ProductTariffsCommandTests
{
    private const string ProductCode = "TEST-PRODUCT";
    private const string Response = """
        {
          "code":"TEST-PRODUCT",
          "single_register_electricity_tariffs":{
            "_A":{
              "direct_debit_monthly":{"code":"E-1R-TEST-A"},
              "prepayment":{"code":"E-1R-TEST-A"}
            },
            "_B":{"direct_debit_monthly":{"code":"E-1R-TEST-B"}}
          },
          "single_register_gas_tariffs":{
            "_A":{"direct_debit_monthly":{"code":"G-1R-TEST-A"}}
          }
        }
        """;

    [Theory]
    [InlineData("json")]
    [InlineData("table")]
    [InlineData("tsv")]
    public async Task ListsAllOptionsInTheRequestedFormat(string format)
    {
        var calls = 0;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            calls++;
            Assert.Equal($"https://api.octopus.energy/v1/products/{ProductCode}/", request.RequestUri!.AbsoluteUri);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(Response));
        }));
        using var connection = CreateConnection(httpClient);
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection, stdio);

        int code = await app.RunAsync(["product", "tariffs", ProductCode, "-o", format]);

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal(1, calls);
        if (format == "json")
        {
            using var json = JsonDocument.Parse(stdio.Output.ToString());
            Assert.Equal(4, json.RootElement.GetArrayLength());
            Assert.Equal(ProductCode, json.RootElement[0].GetProperty("product_code").GetString());
            Assert.Equal("E-1R-TEST-A", json.RootElement[0].GetProperty("code").GetString());
            Assert.Equal("prepayment", json.RootElement[1].GetProperty("payment_method").GetString());
            Assert.Equal("gas", json.RootElement[3].GetProperty("fuel").GetString());
        }
        else if (format == "tsv")
        {
            Assert.Equal(string.Join(Environment.NewLine,
                "E-1R-TEST-A\telectricity\t_A\tsingle\tdirect_debit_monthly",
                "E-1R-TEST-A\telectricity\t_A\tsingle\tprepayment",
                "E-1R-TEST-B\telectricity\t_B\tsingle\tdirect_debit_monthly",
                "G-1R-TEST-A\tgas\t_A\tsingle\tdirect_debit_monthly") + Environment.NewLine,
                stdio.Output.ToString());
        }
        else
        {
            string[][] expected =
            [
                ["TARIFF", "FUEL", "GSP", "REGISTER", "PAYMENT"],
                ["E-1R-TEST-A", "electricity", "_A", "single", "direct_debit_monthly"],
                ["E-1R-TEST-A", "electricity", "_A", "single", "prepayment"],
                ["E-1R-TEST-B", "electricity", "_B", "single", "direct_debit_monthly"],
                ["G-1R-TEST-A", "gas", "_A", "single", "direct_debit_monthly"]
            ];
            Assert.Equal(expected, stdio.GetTableRows());
        }
    }

    [Theory]
    [InlineData("_A")]
    [InlineData("A")]
    [InlineData("a")]
    public async Task FiltersFuelAndGspWithoutLosingPaymentOptions(string gsp)
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            Assert.Empty(request.RequestUri!.Query);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(Response));
        }));
        using var connection = CreateConnection(httpClient);
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection, stdio);

        int code = await app.RunAsync(
            ["product", "tariffs", ProductCode, "--fuel", "electricity", "--gsp", gsp]);
        using var json = JsonDocument.Parse(stdio.Output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal(2, json.RootElement.GetArrayLength());
        Assert.Equal("direct_debit_monthly", json.RootElement[0].GetProperty("payment_method").GetString());
        Assert.Equal("prepayment", json.RootElement[1].GetProperty("payment_method").GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("table")]
    [InlineData("tsv")]
    public async Task SelectedFieldsIncludeTheProductCodeInRequestedOrder(string? format)
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(Response))));
        using var connection = CreateConnection(httpClient);
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection, stdio);
        string[] outputArgs = format is null ? [] : ["-o", format];

        int code = await app.RunAsync(
            ["product", "tariffs", ProductCode, "--fuel", "gas",
                "--fields", "gsp_group,code,product_code", .. outputArgs]);

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        if (format == "tsv")
        {
            Assert.Equal($"_A\tG-1R-TEST-A\t{ProductCode}{Environment.NewLine}", stdio.Output.ToString());
        }
        else
        {
            string[][] expected =
            [
                ["GSP", "TARIFF", "PRODUCT"],
                ["_A", "G-1R-TEST-A", ProductCode]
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
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(Response))));
        using var connection = CreateConnection(httpClient);
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection, stdio);

        int code = await app.RunAsync(["product", "tariffs", ProductCode, "--gsp", "_Z", "-o", format]);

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
            Assert.Equal(["TARIFF", "FUEL", "GSP", "REGISTER", "PAYMENT"], Assert.Single(stdio.GetTableRows()));
        }
    }

    [Theory]
    [InlineData("product tariffs")]
    [InlineData("product tariffs P --fuel water")]
    [InlineData("product tariffs P --fields unknown")]
    [InlineData("product tariffs P --output json --fields code")]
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

    [Fact]
    public async Task BlankGspFailsBeforeRequesting()
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["product", "tariffs", ProductCode, "--gsp", " "]);

        Assert.Equal(2, code);
        Assert.Empty(stdio.Output.ToString());
        Assert.NotEmpty(stdio.Error.ToString());
        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task HelpDoesNotRequireCredentials()
    {
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(stdio);

        int code = await app.RunAsync(["product", "tariffs", "--help"]);

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Contains("--gsp", stdio.Output.ToString());
        Assert.Contains("--fuel", stdio.Output.ToString());
        Assert.Contains("register_type", stdio.Output.ToString());
    }

    [Fact]
    public async Task PreservesApiErrorsOnStderr()
    {
        const string response = """{"detail":"Product not found."}""";
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(response, HttpStatusCode.NotFound))));
        using var connection = CreateConnection(httpClient);
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection, stdio);

        int code = await app.RunAsync(["product", "tariffs", ProductCode]);

        Assert.Equal(1, code);
        Assert.Empty(stdio.Output.ToString());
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

        int code = await app.RunAsync(["product", "tariffs", ProductCode], cts.Token);

        Assert.Equal(130, code);
        Assert.Empty(stdio.Output.ToString());
        Assert.Contains("cancelled", stdio.Error.ToString());
        connection.VerifyNoOtherCalls();
    }

    private static Connection CreateConnection(HttpClient httpClient) =>
        new(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));
}
