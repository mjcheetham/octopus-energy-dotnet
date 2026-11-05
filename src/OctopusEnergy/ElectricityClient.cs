namespace Mjcheetham.OctopusEnergy;

public sealed class ElectricityClient : IElectricityClient
{
    public ElectricityClient(IConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        MeterPoints = new ElectricityMeterPointsClient(connection);
        Consumption = new ConsumptionClient(connection, "electricity-meter-points", supportsHalfHourly: true);
    }

    public IElectricityMeterPointsClient MeterPoints { get; }

    public IConsumptionClient Consumption { get; }
}
