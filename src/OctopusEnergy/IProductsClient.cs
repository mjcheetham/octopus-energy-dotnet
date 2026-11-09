namespace Mjcheetham.OctopusEnergy;

public interface IProductsClient
{
    /// <summary>Fetches metadata for a known product, without regional tariff or pricing details.</summary>
    /// <param name="productCode">The product code returned by the catalogue.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<Product> Get(string productCode, CancellationToken ct = default);

    /// <summary>Fetches a product's regional tariff options in one request, without price histories.</summary>
    /// <param name="productCode">The product code returned by the catalogue.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<IReadOnlyList<ProductTariff>> GetTariffs(string productCode, CancellationToken ct = default);

    /// <summary>Fetches every matching catalogue page, preserving the server's ordering.</summary>
    /// <param name="request">Optional product filters and availability time.</param>
    /// <param name="ct">Cancels requests, including subsequent pages.</param>
    Task<IReadOnlyList<Product>> GetAll(
        ProductRequest? request = null,
        CancellationToken ct = default);

    /// <summary>Fetches one catalogue page without following pagination links.</summary>
    /// <param name="request">Optional product filters and availability time.</param>
    /// <param name="page">The one-based page number.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<ApiPage<Product>> GetPage(
        ProductRequest? request = null,
        int page = 1,
        CancellationToken ct = default);
}
