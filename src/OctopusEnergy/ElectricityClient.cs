namespace Mjcheetham.OctopusEnergy;

public sealed class ElectricityClient : IElectricityClient
{
    public ElectricityClient(IConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        Consumption = new ConsumptionClient(connection, "electricity-meter-points", supportsHalfHourly: true);
    }

    public IConsumptionClient Consumption { get; }
}
