namespace Mjcheetham.OctopusEnergy;

public interface IOctopusClient
{
    IConnection Connection { get; }

    IElectricityClient Electricity { get; }

    IGasClient Gas { get; }
}
