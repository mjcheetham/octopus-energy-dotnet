namespace Mjcheetham.OctopusEnergy;

public sealed class OctopusClient : IOctopusClient
{
    public OctopusClient(IConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        Connection = connection;
        Electricity = new ElectricityClient(connection);
        Gas = new GasClient(connection);
    }

    public IConnection Connection { get; }

    public IElectricityClient Electricity { get; }

    public IGasClient Gas { get; }
}
