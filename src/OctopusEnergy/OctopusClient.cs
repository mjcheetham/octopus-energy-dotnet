namespace Mjcheetham.OctopusEnergy;

public sealed class OctopusClient : IOctopusClient
{
    public OctopusClient(IConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        Connection = connection;
        Accounts = new AccountsClient(connection);
        Products = new ProductsClient(connection);
        Electricity = new ElectricityClient(connection);
        Gas = new GasClient(connection);
    }

    public IConnection Connection { get; }

    public IAccountsClient Accounts { get; }

    public IProductsClient Products { get; }

    public IElectricityClient Electricity { get; }

    public IGasClient Gas { get; }
}
