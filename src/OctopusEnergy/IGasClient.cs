namespace Mjcheetham.OctopusEnergy;

public interface IGasClient
{
    IConsumptionClient Consumption { get; }

    IGasTariffsClient Tariffs { get; }
}
