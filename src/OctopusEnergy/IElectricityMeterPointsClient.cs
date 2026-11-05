namespace Mjcheetham.OctopusEnergy;

public interface IElectricityMeterPointsClient
{
    /// <summary>Looks up an electricity meter point's GSP group and profile class.</summary>
    /// <param name="mpan">The electricity meter point's MPAN.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<ElectricityMeterPointDetails> Get(string mpan, CancellationToken ct = default);
}
