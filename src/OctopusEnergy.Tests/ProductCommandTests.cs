using System.Net;
using System.Text.Json;
using Moq;
using Mjcheetham.OctopusEnergy.Cli;

namespace Mjcheetham.OctopusEnergy.Tests;

[Collection(nameof(CliConsoleCollection))]
public sealed class ProductCommandTests
{
    private const string ProductCode = "TEST-PRODUCT";
    private const string Description = "[unknown] A plain product description.";

    [Fact]
    public async Task ListDefaultsTo100WithoutFetchingAnotherPage()
    {
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<Product>>(
                new Uri("products/", UriKind.Relative), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiPage<Product>
            {
                Count = 200,
                Next = new Uri("?page=2", UriKind.Relative),
                Results = Enumerable.Range(0, 100).Select(index => CreateProduct($"PRODUCT-{index}")).ToArray()
            });
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["product", "list"]);
        using var json = JsonDocument.Parse(stdio.Output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal(100, json.RootElement.GetArrayLength());
        Assert.Equal("PRODUCT-0", json.RootElement[0].GetProperty("code").GetString());
        connection.Verify(value => value.Get<ApiPage<Product>>(
            It.IsAny<Uri>(), It.IsAny<CancellationToken>()), Times.Once);
        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ListLimitFetchesOnlyEnoughPages()
    {
        var connection = CreateConnection();
        connection.SetupSequence(value => value.Get<ApiPage<Product>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiPage<Product>
            {
                Count = 3,
                Next = new Uri("?page=2", UriKind.Relative),
                Results = [CreateProduct("PRODUCT-B")]
            })
            .ReturnsAsync(new ApiPage<Product>
            {
                Count = 3,
                Next = new Uri("?page=3", UriKind.Relative),
                Results = [CreateProduct("PRODUCT-A")]
            });
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["product", "list", "-L", "2"]);
        using var json = JsonDocument.Parse(stdio.Output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal(2, json.RootElement.GetArrayLength());
        Assert.Equal("PRODUCT-B", json.RootElement[0].GetProperty("code").GetString());
        Assert.Equal("PRODUCT-A", json.RootElement[1].GetProperty("code").GetString());
        connection.Verify(value => value.Get<ApiPage<Product>>(
            It.IsAny<Uri>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task ListAllPassesFiltersAndFollowsTheServerNextLink()
    {
        var uris = new List<Uri>();
        var connection = CreateConnection();
        connection.Setup(value => value.Get<ApiPage<Product>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .Returns((Uri uri, CancellationToken ct) =>
            {
                uris.Add(uri);
                return Task.FromResult(new ApiPage<Product>
                {
                    Count = 2,
                    Next = uris.Count == 1 ? new Uri("?page=3", UriKind.Relative) : null,
                    Results = [CreateProduct($"PRODUCT-{uris.Count}")]
                });
            });
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(
            ["product", "list", "--all", "--variable", "false", "--green", "true",
                "--tracker", "false", "--prepay", "true", "--business", "false",
                "--brand", "EXAMPLE & ENERGY", "--available-at", "2026-10-25T01:30:00+01:00"]);
        using var json = JsonDocument.Parse(stdio.Output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal(2, json.RootElement.GetArrayLength());
        Assert.Equal(2, uris.Count);
        var query = uris[0].Query.TrimStart('?').Split('&')
            .Select(parameter => parameter.Split('=', 2))
            .ToDictionary(parameter => parameter[0], parameter => Uri.UnescapeDataString(parameter[1]));
        Assert.Equal("false", query["is_variable"]);
        Assert.Equal("true", query["is_green"]);
        Assert.Equal("false", query["is_tracker"]);
        Assert.Equal("true", query["is_prepay"]);
        Assert.Equal("false", query["is_business"]);
        Assert.Equal("EXAMPLE & ENERGY", query["brand"]);
        Assert.Equal("2026-10-25T01:30:00.0000000+01:00", query["available_at"]);
        Assert.Equal("?page=3", uris[1].Query);
    }

    [Theory]
    [InlineData("json")]
    [InlineData("table")]
    [InlineData("tsv")]
    public async Task ViewUsesTheRequestedOutputFormat(string format)
    {
        var connection = CreateConnection();
        connection.Setup(value => value.Get<Product>(
                new Uri($"products/{ProductCode}/", UriKind.Relative), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateProduct());
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["product", "view", ProductCode, "-o", format]);

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        if (format == "json")
        {
            using var json = JsonDocument.Parse(stdio.Output.ToString());
            Assert.Equal(ProductCode, json.RootElement.GetProperty("code").GetString());
            Assert.Equal("Example [product]", json.RootElement.GetProperty("display_name").GetString());
            Assert.Equal(Description, json.RootElement.GetProperty("description").GetString());
            Assert.Equal(JsonValueKind.Array, json.RootElement.GetProperty("links").ValueKind);
        }
        else if (format == "tsv")
        {
            Assert.Equal($"{ProductCode}\tExample [product]\tEXAMPLE_ENERGY{Environment.NewLine}",
                stdio.Output.ToString());
        }
        else
        {
            string[][] expected =
            [
                ["CODE", "NAME", "BRAND"],
                [ProductCode, "Example [product]", "EXAMPLE_ENERGY"]
            ];
            Assert.Equal(expected, stdio.GetTableRows());
        }
    }

    [Theory]
    [InlineData("list", null)]
    [InlineData("list", "table")]
    [InlineData("list", "tsv")]
    [InlineData("view", null)]
    [InlineData("view", "table")]
    [InlineData("view", "tsv")]
    public async Task SelectedFieldsPreserveOrderAndLiteralText(string command, string? format)
    {
        var connection = CreateConnection();
        connection.Setup(value => value.Get<Product>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateProduct());
        connection.Setup(value => value.Get<ApiPage<Product>>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApiPage<Product> { Count = 1, Results = [CreateProduct()] });
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);
        string[] commandArgs = command == "list" ? ["product", "list"] : ["product", "view", ProductCode];
        string[] outputArgs = format is null ? [] : ["-o", format];

        int code = await app.RunAsync(
            [.. commandArgs, "--fields", "term,code,description", .. outputArgs]);

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        if (format == "tsv")
        {
            Assert.Equal($"\t{ProductCode}\t{Description}{Environment.NewLine}", stdio.Output.ToString());
        }
        else
        {
            string[][] expected =
            [
                ["TERM (MONTHS)", "CODE", "DESCRIPTION"],
                ["-", ProductCode, Description]
            ];
            Assert.Equal(expected, stdio.GetTableRows());
        }
    }

    [Theory]
    [InlineData("product view")]
    [InlineData("product list --limit 0")]
    [InlineData("product list --limit invalid")]
    [InlineData("product list --all --limit 2")]
    [InlineData("product list --available-at invalid")]
    [InlineData("product list --variable invalid")]
    [InlineData("product list --variable")]
    [InlineData("product list --fields unknown")]
    [InlineData("product view TEST-PRODUCT --output json --fields code")]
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
    [InlineData("product --help")]
    [InlineData("product list --help")]
    [InlineData("product view --help")]
    public async Task HelpDoesNotRequireCredentials(string arguments)
    {
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(stdio);

        int code = await app.RunAsync(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal(0, code);
        Assert.Contains("product", stdio.Output.ToString());
        Assert.Empty(stdio.Error.ToString());
    }

    [Fact]
    public async Task ViewPreservesApiErrorsOnStderr()
    {
        const string response = """{"detail":"Product not found."}""";
        var connection = CreateConnection();
        connection.Setup(value => value.Get<Product>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(HttpStatusCode.NotFound,
                new Uri($"https://api.octopus.energy/v1/products/{ProductCode}/"), response));
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["product", "view", ProductCode]);

        Assert.Equal(1, code);
        Assert.Empty(stdio.Output.ToString());
        Assert.Contains("404", stdio.Error.ToString());
        Assert.Contains(response, stdio.Error.ToString());
    }

    [Fact]
    public async Task ListPreservesCancellationExitCode()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["product", "list"], cts.Token);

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

    private static Product CreateProduct(string code = ProductCode) => new()
    {
        Code = code,
        FullName = "Example Product",
        DisplayName = "Example [product]",
        Description = Description,
        AvailableFrom = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero),
        IsRestricted = false,
        Links = [],
        Brand = "EXAMPLE_ENERGY"
    };
}
