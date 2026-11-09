using System.Globalization;

namespace Mjcheetham.OctopusEnergy;

public sealed class ProductsClient : IProductsClient
{
    private readonly IConnection _connection;

    public ProductsClient(IConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        _connection = connection;
    }

    public Task<Product> Get(string productCode, CancellationToken ct = default)
    {
        var endpoint = CreateProductEndpoint(productCode, ct);
        return _connection.Get<Product>(endpoint, ct);
    }

    public async Task<IReadOnlyList<ProductTariff>> GetTariffs(string productCode, CancellationToken ct = default)
    {
        var endpoint = CreateProductEndpoint(productCode, ct);
        var response = await _connection.Get<ProductTariffsResponse>(endpoint, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();

        var tariffs = new List<ProductTariff>();

        void AddTariffs(
            Dictionary<string, Dictionary<string, ProductTariffsResponse.TariffDefinition?>?>? regions,
            string fuel,
            string registerType)
        {
            if (regions is null)
            {
                return;
            }

            foreach (var (region, paymentMethods) in regions)
            {
                if (paymentMethods is null)
                {
                    continue;
                }

                foreach (var (paymentMethod, tariff) in paymentMethods)
                {
                    ct.ThrowIfCancellationRequested();
                    if (tariff is null)
                    {
                        continue;
                    }

                    tariffs.Add(new ProductTariff
                    {
                        ProductCode = response.Code,
                        Code = tariff.Code,
                        Fuel = fuel,
                        GspGroup = region,
                        RegisterType = registerType,
                        PaymentMethod = paymentMethod
                    });
                }
            }
        }

        AddTariffs(response.SingleRegisterElectricityTariffs, "electricity", "single");
        AddTariffs(response.DualRegisterElectricityTariffs, "electricity", "dual");
        AddTariffs(response.FourRateEvElectricityTariffs, "electricity", "four-rate-ev");
        AddTariffs(response.SingleRegisterGasTariffs, "gas", "single");
        return tariffs.AsReadOnly();
    }

    public async Task<IReadOnlyList<Product>> GetAll(
        ProductRequest? request = null,
        CancellationToken ct = default)
    {
        var endpoint = CreateEndpoint(request, 1);
        ct.ThrowIfCancellationRequested();

        var uri = new Uri(_connection.BaseAddress, endpoint);
        var visitedPages = new HashSet<Uri>();
        var products = new List<Product>();

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            if (!visitedPages.Add(uri))
            {
                throw new InvalidOperationException("The API returned a repeated pagination link.");
            }

            var page = await _connection.Get<ApiPage<Product>>(uri, ct).ConfigureAwait(false);
            products.AddRange(page.Results);

            if (page.Next is null)
            {
                return products.AsReadOnly();
            }

            uri = new Uri(uri, page.Next);
        }
    }

    public Task<ApiPage<Product>> GetPage(
        ProductRequest? request = null,
        int page = 1,
        CancellationToken ct = default)
    {
        var endpoint = CreateEndpoint(request, page);
        ct.ThrowIfCancellationRequested();

        return _connection.Get<ApiPage<Product>>(endpoint, ct);
    }

    private static Uri CreateProductEndpoint(string productCode, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productCode);
        ct.ThrowIfCancellationRequested();

        if (productCode is "." or "..")
        {
            throw new ArgumentException("A product code cannot be a relative path segment.", nameof(productCode));
        }

        return new Uri($"products/{Uri.EscapeDataString(productCode)}/", UriKind.Relative);
    }

    private static Uri CreateEndpoint(ProductRequest? request, int page)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        var parameters = new List<KeyValuePair<string, string>>();

        void AddBoolean(string name, bool? value)
        {
            if (value is { } filter)
            {
                parameters.Add(new(name, filter ? "true" : "false"));
            }
        }

        AddBoolean("is_variable", request?.IsVariable);
        AddBoolean("is_green", request?.IsGreen);
        AddBoolean("is_tracker", request?.IsTracker);
        AddBoolean("is_prepay", request?.IsPrepay);
        AddBoolean("is_business", request?.IsBusiness);

        if (request?.Brand is { } brand)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(brand);
            parameters.Add(new("brand", brand));
        }

        if (request?.AvailableAt is { } availableAt)
        {
            parameters.Add(new("available_at", availableAt.ToString("O", CultureInfo.InvariantCulture)));
        }

        if (page != 1)
        {
            parameters.Add(new("page", page.ToString(CultureInfo.InvariantCulture)));
        }

        var query = string.Join("&", parameters.Select(parameter => $"{parameter.Key}={Uri.EscapeDataString(parameter.Value)}"));
        return new Uri(query.Length == 0 ? "products/" : $"products/?{query}", UriKind.Relative);
    }
}
