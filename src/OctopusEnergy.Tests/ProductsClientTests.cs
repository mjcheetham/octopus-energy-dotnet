using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Moq;

namespace Mjcheetham.OctopusEnergy.Tests;

public sealed class ProductsClientTests
{
    private const string ProductsUrl = "https://api.octopus.energy/v1/products/";
    private const string ProductCode = "TEST-VAR-26-01-01";
    private const string EmptyPage = """{"count":0,"next":null,"previous":null,"results":[]}""";

    [Fact]
    public async Task UsesTheInjectedConnectionAndCancellationTokenForEveryOperation()
    {
        using var cts = new CancellationTokenSource();
        var ct = cts.Token;
        var product = CreateProduct(ProductCode);
        var page = new ApiPage<Product> { Count = 0, Results = [] };
        var productUri = new Uri($"products/{ProductCode}/", UriKind.Relative);
        var pageUri = new Uri("products/?page=2", UriKind.Relative);
        var allUri = new Uri(ProductsUrl);
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.SetupGet(value => value.BaseAddress).Returns(new Uri("https://api.octopus.energy/v1/"));
        connection.Setup(value => value.Get<Product>(productUri, ct)).ReturnsAsync(product);
        connection.Setup(value => value.Get<ApiPage<Product>>(pageUri, ct)).ReturnsAsync(page);
        connection.Setup(value => value.Get<ApiPage<Product>>(allUri, ct)).ReturnsAsync(page);
        IOctopusClient client = new OctopusClient(connection.Object);

        Assert.Same(product, await client.Products.Get(ProductCode, ct));
        Assert.Same(page, await client.Products.GetPage(page: 2, ct: ct));
        Assert.Empty(await client.Products.GetAll(ct: ct));

        connection.Verify(value => value.Get<Product>(productUri, ct), Times.Once);
        connection.Verify(value => value.Get<ApiPage<Product>>(pageUri, ct), Times.Once);
        connection.Verify(value => value.Get<ApiPage<Product>>(allUri, ct), Times.Once);
    }

    [Theory]
    [InlineData("MiXeD", "products/MiXeD/")]
    [InlineData("TEST/ ?#+%", "products/TEST%2F%20%3F%23%2B%25/")]
    public async Task EscapesProductCodesWithoutChangingTheirCase(string code, string expectedEndpoint)
    {
        var product = CreateProduct(code);
        var endpoint = new Uri(expectedEndpoint, UriKind.Relative);
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.Setup(value => value.Get<Product>(endpoint, It.IsAny<CancellationToken>())).ReturnsAsync(product);
        var client = new OctopusClient(connection.Object);

        Assert.Same(product, await client.Products.Get(code));

        connection.Verify(value => value.Get<Product>(endpoint, It.IsAny<CancellationToken>()), Times.Once);
        connection.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadsCatalogueAndLookupMetadataWithoutReflection(bool lookup)
    {
        var productJson = CreateProductJson(includeDirection: !lookup, term: lookup ? "null" : "12");

        if (lookup)
        {
            productJson = productJson[..^1] + """
                ,
                "single_register_electricity_tariffs": {
                  "_A": {"direct_debit_monthly": {"code": "TEST-TARIFF", "standard_unit_rate_inc_vat": 21.1234}}
                },
                "sample_quotes": {"_A": {}}
                }
                """;
        }

        var response = lookup ? productJson : CreatePage(productJson, count: 1);
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            Assert.Equal(lookup ? ProductsUrl + ProductCode + "/" : ProductsUrl, request.RequestUri!.AbsoluteUri);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(response));
        }));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        Product product = lookup
            ? await client.Products.Get(ProductCode)
            : Assert.Single((await client.Products.GetPage()).Results);

        Assert.Equal(ProductCode, product.Code);
        Assert.Equal("Example Variable Product", product.FullName);
        Assert.Equal("Example Product", product.DisplayName);
        Assert.Equal("An example product.", product.Description);
        Assert.Equal("EXAMPLE_ENERGY", product.Brand);
        Assert.Equal(lookup ? null : "IMPORT", product.Direction);
        Assert.Equal(lookup ? (int?)null : 12, product.Term);
        Assert.True(product.IsVariable);
        Assert.True(product.IsGreen);
        Assert.False(product.IsTracker);
        Assert.False(product.IsPrepay);
        Assert.False(product.IsBusiness);
        Assert.False(product.IsRestricted);
        Assert.Equal(new DateTimeOffset(2026, 3, 29, 2, 0, 0, TimeSpan.FromHours(1)), product.AvailableFrom);
        Assert.Null(product.AvailableTo);
        ApiLink link = Assert.Single(product.Links);
        Assert.Equal(new Uri(ProductsUrl + ProductCode + "/"), link.Href);
        Assert.Equal("GET", link.Method);
        Assert.Equal("self", link.Rel);
    }

    [Fact]
    public async Task SerializesFiltersIncludingFalseValuesAndEscapedOffsets()
    {
        Uri? requestedUri = null;
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            requestedUri = request.RequestUri;
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(EmptyPage));
        }));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);
        var request = new ProductRequest
        {
            IsVariable = false,
            IsGreen = true,
            IsTracker = false,
            IsPrepay = true,
            IsBusiness = false,
            Brand = "EXAMPLE & ENERGY",
            AvailableAt = new DateTimeOffset(2026, 3, 29, 2, 0, 0, TimeSpan.FromHours(1))
        };
        var originalCulture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            await client.Products.GetPage(request, page: 2);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }

        Assert.NotNull(requestedUri);
        Assert.Equal("/v1/products/", requestedUri.AbsolutePath);
        Assert.Contains("%26", requestedUri.Query);
        Assert.Contains("%2B01%3A00", requestedUri.Query);
        var query = requestedUri.Query.TrimStart('?').Split('&')
            .Select(parameter => parameter.Split('=', 2))
            .ToDictionary(parameter => parameter[0], parameter => Uri.UnescapeDataString(parameter[1]));

        Assert.Equal(8, query.Count);
        Assert.Equal("false", query["is_variable"]);
        Assert.Equal("true", query["is_green"]);
        Assert.Equal("false", query["is_tracker"]);
        Assert.Equal("true", query["is_prepay"]);
        Assert.Equal("false", query["is_business"]);
        Assert.Equal("EXAMPLE & ENERGY", query["brand"]);
        Assert.Equal("2026-03-29T02:00:00.0000000+01:00", query["available_at"]);
        Assert.Equal("2", query["page"]);
    }

    [Fact]
    public async Task GetPageReturnsPaginationMetadataWithoutFollowingNext()
    {
        var calls = 0;
        var json = CreatePage(CreateProductJson(), count: 250, next: "?page=3", previous: "?page=1");
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            calls++;
            Assert.Equal("?page=2", request.RequestUri!.Query);
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(json));
        }));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        var page = await client.Products.GetPage(page: 2);

        Assert.Equal(250, page.Count);
        Assert.Equal(new Uri("?page=3", UriKind.Relative), page.Next);
        Assert.Equal(new Uri("?page=1", UriKind.Relative), page.Previous);
        Assert.Equal(ProductCode, Assert.Single(page.Results).Code);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(ProductsUrl + "?is_green=true&page=2")]
    [InlineData("?is_green=true&page=2")]
    public async Task FollowsPaginationLinksAndPreservesServerOrder(string next)
    {
        var uris = new List<Uri>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler((request, ct) =>
        {
            uris.Add(request.RequestUri!);
            var json = uris.Count switch
            {
                1 => CreatePage(CreateProductJson("PRODUCT-B"), count: 2, next: next),
                2 => CreatePage(CreateProductJson("PRODUCT-A"), count: 2),
                _ => throw new InvalidOperationException("Unexpected page request.")
            };
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(json));
        }));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        var products = await client.Products.GetAll(new ProductRequest { IsGreen = true });

        Assert.Equal(["PRODUCT-B", "PRODUCT-A"], products.Select(product => product.Code));
        Assert.Equal(
            [ProductsUrl + "?is_green=true", ProductsUrl + "?is_green=true&page=2"],
            uris.Select(uri => uri.AbsoluteUri));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(".")]
    [InlineData("..")]
    public async Task RejectsInvalidProductCodesBeforeRequesting(string? code)
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        var client = new OctopusClient(connection.Object);

        await Assert.ThrowsAnyAsync<ArgumentException>(() => client.Products.Get(code!));

        connection.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(-1, null)]
    [InlineData(1, "")]
    [InlineData(1, " ")]
    public async Task RejectsInvalidPageOrBrandBeforeRequesting(int page, string? brand)
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        var client = new OctopusClient(connection.Object);

        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            client.Products.GetPage(new ProductRequest { Brand = brand }, page));

        connection.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectsMissingOrNullRequiredMetadata(bool nullBrand)
    {
        var json = nullBrand
            ? CreateProductJson().Replace("\"brand\": \"EXAMPLE_ENERGY\"", "\"brand\": null")
            : CreateProductJson().Replace($"\"code\": \"{ProductCode}\",", "");
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(json))));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        await Assert.ThrowsAsync<JsonException>(() => client.Products.Get(ProductCode));
    }

    [Theory]
    [InlineData("get")]
    [InlineData("get-page")]
    [InlineData("get-all")]
    public async Task HonorsCancellationBeforeUsingTheConnection(string operation)
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        var client = new OctopusClient(connection.Object);

        Task Invoke() => operation switch
        {
            "get" => client.Products.Get(ProductCode, cts.Token),
            "get-page" => client.Products.GetPage(ct: cts.Token),
            _ => client.Products.GetAll(ct: cts.Token)
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(Invoke);

        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task HonorsCancellationBetweenPages()
    {
        using var cts = new CancellationTokenSource();
        var ct = cts.Token;
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.SetupGet(value => value.BaseAddress).Returns(new Uri("https://api.octopus.energy/v1/"));
        connection.Setup(value => value.Get<ApiPage<Product>>(new Uri(ProductsUrl), ct))
            .Callback(() => cts.Cancel())
            .ReturnsAsync(new ApiPage<Product>
            {
                Count = 2,
                Next = new Uri("?page=2", UriKind.Relative),
                Results = [CreateProduct(ProductCode)]
            });
        var client = new OctopusClient(connection.Object);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.Products.GetAll(ct: ct));

        connection.Verify(value => value.Get<ApiPage<Product>>(It.IsAny<Uri>(), ct), Times.Once);
    }

    [Fact]
    public async Task RejectsRepeatedPaginationLinks()
    {
        var calls = 0;
        var json = CreatePage(CreateProductJson(), count: 2, next: "?page=2");
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
        {
            calls++;
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(json));
        }));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.Products.GetAll());

        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task RejectsPaginationOutsideTheConfiguredApi()
    {
        var calls = 0;
        var json = CreatePage(CreateProductJson(), count: 2, next: "https://elsewhere.example/v1/products/?page=2");
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
        {
            calls++;
            return Task.FromResult(StubHttpMessageHandler.JsonResponse(json));
        }));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        await Assert.ThrowsAsync<ArgumentException>(() => client.Products.GetAll());

        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task PreservesLookupApiErrors()
    {
        const string response = """{"detail":"Product not found."}""";
        using var httpClient = new HttpClient(new StubHttpMessageHandler((_, ct) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(response, HttpStatusCode.NotFound))));
        using var connection = CreateConnection(httpClient);
        var client = new OctopusClient(connection);

        var exception = await Assert.ThrowsAsync<ApiException>(() => client.Products.Get(ProductCode));

        Assert.Equal(HttpStatusCode.NotFound, exception.StatusCode);
        Assert.Equal(new Uri(ProductsUrl + ProductCode + "/"), exception.RequestUri);
        Assert.Equal(response, exception.ResponseBody);
    }

    private static Connection CreateConnection(HttpClient httpClient) =>
        new(new ProductHeaderValue("octo-tests"), httpClient, new Credentials("test-api-key"));

    private static Product CreateProduct(string code) => new()
    {
        Code = code,
        FullName = "Example Variable Product",
        DisplayName = "Example Product",
        Description = "An example product.",
        IsRestricted = false,
        AvailableFrom = DateTimeOffset.UnixEpoch,
        Links = [],
        Brand = "EXAMPLE_ENERGY"
    };

    private static string CreateProductJson(
        string code = ProductCode, bool includeDirection = true, string term = "12")
    {
        var direction = includeDirection ? "\"direction\": \"IMPORT\"," : "";
        return $$"""
            {
              "code": "{{code}}",
              {{direction}}
              "full_name": "Example Variable Product",
              "display_name": "Example Product",
              "description": "An example product.",
              "is_variable": true,
              "is_green": true,
              "is_tracker": false,
              "is_prepay": false,
              "is_business": false,
              "is_restricted": false,
              "term": {{term}},
              "available_from": "2026-03-29T02:00:00+0100",
              "available_to": null,
              "links": [{"href":"{{ProductsUrl}}{{code}}/","method":"GET","rel":"self"}],
              "brand": "EXAMPLE_ENERGY"
            }
            """;
    }

    private static string CreatePage(string productJson, int count, string? next = null, string? previous = null)
    {
        var nextJson = next is null ? "null" : $"\"{next}\"";
        var previousJson = previous is null ? "null" : $"\"{previous}\"";
        return $$"""
            {"count":{{count}},"next":{{nextJson}},"previous":{{previousJson}},"results":[{{productJson}}]}
            """;
    }
}
