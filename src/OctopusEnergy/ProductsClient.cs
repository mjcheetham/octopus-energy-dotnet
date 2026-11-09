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
        ArgumentException.ThrowIfNullOrWhiteSpace(productCode);
        ct.ThrowIfCancellationRequested();

        if (productCode is "." or "..")
        {
            throw new ArgumentException("A product code cannot be a relative path segment.", nameof(productCode));
        }

        return _connection.Get<Product>(
            new Uri($"products/{Uri.EscapeDataString(productCode)}/", UriKind.Relative), ct);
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
