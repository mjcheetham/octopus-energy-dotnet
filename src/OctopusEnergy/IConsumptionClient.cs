namespace Mjcheetham.OctopusEnergy;

public interface IConsumptionClient
{
    /// <summary>Fetches every matching page, preserving the server's ordering.</summary>
    /// <param name="meterPoint">The electricity MPAN or gas MPRN.</param>
    /// <param name="serialNumber">The meter serial number.</param>
    /// <param name="request">Optional filtering, ordering, grouping, and page size.</param>
    /// <param name="ct">Cancels requests, including subsequent pages.</param>
    Task<IReadOnlyList<ConsumptionReading>> GetAll(
        string meterPoint,
        string serialNumber,
        ConsumptionRequest? request = null,
        CancellationToken ct = default);

    /// <summary>Fetches one page without following pagination links.</summary>
    /// <param name="meterPoint">The electricity MPAN or gas MPRN.</param>
    /// <param name="serialNumber">The meter serial number.</param>
    /// <param name="request">Optional filtering, ordering, grouping, and page size.</param>
    /// <param name="page">The one-based page number.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<ApiPage<ConsumptionReading>> GetPage(
        string meterPoint,
        string serialNumber,
        ConsumptionRequest? request = null,
        int page = 1,
        CancellationToken ct = default);
}
