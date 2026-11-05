namespace Mjcheetham.OctopusEnergy;

public interface IOctopusClient
{
    IConnection Connection { get; }

    IAccountsClient Accounts { get; }

    IElectricityClient Electricity { get; }

    IGasClient Gas { get; }
}
