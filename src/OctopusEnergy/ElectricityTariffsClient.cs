namespace Mjcheetham.OctopusEnergy;

public sealed class ElectricityTariffsClient : IElectricityTariffsClient
{
    public ElectricityTariffsClient(IConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        StandardUnitRates = new TariffRatesClient(connection, "electricity-tariffs", "standard-unit-rates");
        DayUnitRates = new TariffRatesClient(connection, "electricity-tariffs", "day-unit-rates");
        NightUnitRates = new TariffRatesClient(connection, "electricity-tariffs", "night-unit-rates");
        EvDevicePeakUnitRates = new TariffRatesClient(connection, "electricity-tariffs", "ev-device-peak-unit-rates");
        EvDeviceOffPeakUnitRates = new TariffRatesClient(connection, "electricity-tariffs", "ev-device-off-peak-unit-rates");
        StandingCharges = new TariffRatesClient(connection, "electricity-tariffs", "standing-charges");
    }

    public ITariffRatesClient StandardUnitRates { get; }

    public ITariffRatesClient DayUnitRates { get; }

    public ITariffRatesClient NightUnitRates { get; }

    public ITariffRatesClient EvDevicePeakUnitRates { get; }

    public ITariffRatesClient EvDeviceOffPeakUnitRates { get; }

    public ITariffRatesClient StandingCharges { get; }
}
