namespace Mjcheetham.OctopusEnergy;

public interface IElectricityClient
{
    IElectricityMeterPointsClient MeterPoints { get; }

    IConsumptionClient Consumption { get; }

    IElectricityTariffsClient Tariffs { get; }
}
