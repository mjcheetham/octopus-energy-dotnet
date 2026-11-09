namespace Mjcheetham.OctopusEnergy;

public interface IElectricityTariffsClient
{
    ITariffRatesClient StandardUnitRates { get; }

    ITariffRatesClient DayUnitRates { get; }

    ITariffRatesClient NightUnitRates { get; }

    ITariffRatesClient EvDevicePeakUnitRates { get; }

    ITariffRatesClient EvDeviceOffPeakUnitRates { get; }

    ITariffRatesClient StandingCharges { get; }
}
