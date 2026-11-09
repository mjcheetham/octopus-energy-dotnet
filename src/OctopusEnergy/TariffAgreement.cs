using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

/// <summary>A tariff agreement associated with an electricity or gas meter point.</summary>
public sealed class TariffAgreement
{
    [JsonPropertyName("tariff_code")]
    public required string TariffCode { get; init; }

    [JsonPropertyName("valid_from")]
    public required DateTimeOffset ValidFrom { get; init; }

    [JsonPropertyName("valid_to")]
    public DateTimeOffset? ValidTo { get; init; }
}
