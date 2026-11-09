namespace Mjcheetham.OctopusEnergy;

public interface IGasTariffsClient
{
    ITariffRatesClient StandardUnitRates { get; }

    ITariffRatesClient StandingCharges { get; }
}
