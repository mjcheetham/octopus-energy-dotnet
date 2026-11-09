namespace Mjcheetham.OctopusEnergy;

public sealed class GasTariffsClient : IGasTariffsClient
{
    public GasTariffsClient(IConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        StandardUnitRates = new TariffRatesClient(connection, "gas-tariffs", "standard-unit-rates");
        StandingCharges = new TariffRatesClient(connection, "gas-tariffs", "standing-charges");
    }

    public ITariffRatesClient StandardUnitRates { get; }

    public ITariffRatesClient StandingCharges { get; }
}
