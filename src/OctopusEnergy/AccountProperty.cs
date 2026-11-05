using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

public sealed class AccountProperty
{
    [JsonPropertyName("id")]
    public required long Id { get; init; }

    [JsonPropertyName("moved_in_at")]
    public DateTimeOffset? MovedInAt { get; init; }

    [JsonPropertyName("moved_out_at")]
    public DateTimeOffset? MovedOutAt { get; init; }

    [JsonPropertyName("address_line_1")]
    public string? AddressLine1 { get; init; }

    [JsonPropertyName("address_line_2")]
    public string? AddressLine2 { get; init; }

    [JsonPropertyName("address_line_3")]
    public string? AddressLine3 { get; init; }

    [JsonPropertyName("town")]
    public string? Town { get; init; }

    [JsonPropertyName("county")]
    public string? County { get; init; }

    [JsonPropertyName("postcode")]
    public string? Postcode { get; init; }

    [JsonPropertyName("electricity_meter_points")]
    public required IReadOnlyList<ElectricityMeterPoint> ElectricityMeterPoints { get; init; }

    [JsonPropertyName("gas_meter_points")]
    public required IReadOnlyList<GasMeterPoint> GasMeterPoints { get; init; }

    public string GetAddress() =>
        string.Join(", ", new[] { AddressLine1, AddressLine2, AddressLine3, Town, County, Postcode }
            .Where(part => !string.IsNullOrWhiteSpace(part)));
}
