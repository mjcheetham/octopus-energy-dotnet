namespace Mjcheetham.OctopusEnergy;

public sealed class GasClient : IGasClient
{
    public GasClient(IConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        Consumption = new ConsumptionClient(connection, "gas-meter-points", supportsHalfHourly: false);
        Tariffs = new GasTariffsClient(connection);
    }

    public IConsumptionClient Consumption { get; }

    public IGasTariffsClient Tariffs { get; }
}
