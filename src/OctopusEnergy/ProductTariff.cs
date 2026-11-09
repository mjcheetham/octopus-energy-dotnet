using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

/// <summary>A regional tariff option advertised by a product.</summary>
public sealed class ProductTariff
{
    [JsonPropertyName("product_code")]
    public required string ProductCode { get; init; }

    [JsonPropertyName("code")]
    public required string Code { get; init; }

    /// <summary>The fuel: electricity or gas.</summary>
    [JsonPropertyName("fuel")]
    public required string Fuel { get; init; }

    /// <summary>The API's GSP group key, such as _A.</summary>
    [JsonPropertyName("gsp_group")]
    public required string GspGroup { get; init; }

    /// <summary>The register type: single, dual, or four-rate-ev.</summary>
    [JsonPropertyName("register_type")]
    public required string RegisterType { get; init; }

    /// <summary>The API's payment option key, such as direct_debit_monthly.</summary>
    [JsonPropertyName("payment_method")]
    public required string PaymentMethod { get; init; }
}
