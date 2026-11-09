using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

internal sealed class ProductTariffsResponse
{
    [JsonPropertyName("code")]
    public required string Code { get; init; }

    [JsonPropertyName("single_register_electricity_tariffs")]
    public Dictionary<string, Dictionary<string, TariffDefinition?>?>? SingleRegisterElectricityTariffs { get; init; }

    [JsonPropertyName("dual_register_electricity_tariffs")]
    public Dictionary<string, Dictionary<string, TariffDefinition?>?>? DualRegisterElectricityTariffs { get; init; }

    [JsonPropertyName("four_rate_ev_electricity_tariffs")]
    public Dictionary<string, Dictionary<string, TariffDefinition?>?>? FourRateEvElectricityTariffs { get; init; }

    [JsonPropertyName("single_register_gas_tariffs")]
    public Dictionary<string, Dictionary<string, TariffDefinition?>?>? SingleRegisterGasTariffs { get; init; }

    internal sealed class TariffDefinition
    {
        [JsonPropertyName("code")]
        public required string Code { get; init; }
    }
}
