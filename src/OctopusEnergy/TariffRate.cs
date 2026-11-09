using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

/// <summary>A tariff price record, with amounts returned unchanged in pence.</summary>
public sealed class TariffRate
{
    /// <summary>Pence per kWh for unit rates, or pence per day for standing charges, excluding VAT.</summary>
    [JsonPropertyName("value_exc_vat")]
    public required decimal ValueExcVat { get; init; }

    /// <summary>The API's VAT-inclusive amount, in the same units as <see cref="ValueExcVat"/>.</summary>
    [JsonPropertyName("value_inc_vat")]
    public required decimal ValueIncVat { get; init; }

    [JsonPropertyName("valid_from")]
    public required DateTimeOffset? ValidFrom { get; init; }

    [JsonPropertyName("valid_to")]
    public required DateTimeOffset? ValidTo { get; init; }

    [JsonPropertyName("payment_method")]
    public required string? PaymentMethod { get; init; }
}
