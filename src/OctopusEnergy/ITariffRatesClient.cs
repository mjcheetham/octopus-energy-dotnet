namespace Mjcheetham.OctopusEnergy;

public interface ITariffRatesClient
{
    /// <summary>Fetches every matching price page, preserving the server's ordering and validity intervals.</summary>
    /// <param name="productCode">The product code containing the tariff.</param>
    /// <param name="tariffCode">The electricity or gas tariff code.</param>
    /// <param name="request">Optional date range and page size.</param>
    /// <param name="ct">Cancels requests, including subsequent pages.</param>
    Task<IReadOnlyList<TariffRate>> GetAll(
        string productCode,
        string tariffCode,
        TariffRateRequest? request = null,
        CancellationToken ct = default);

    /// <summary>Fetches one price page without following pagination links.</summary>
    /// <param name="productCode">The product code containing the tariff.</param>
    /// <param name="tariffCode">The electricity or gas tariff code.</param>
    /// <param name="request">Optional date range and page size.</param>
    /// <param name="page">The one-based page number.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<ApiPage<TariffRate>> GetPage(
        string productCode,
        string tariffCode,
        TariffRateRequest? request = null,
        int page = 1,
        CancellationToken ct = default);
}
