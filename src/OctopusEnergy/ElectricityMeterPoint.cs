using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

public sealed class ElectricityMeterPoint
{
    [JsonPropertyName("mpan")]
    public required string Mpan { get; init; }

    [JsonPropertyName("is_export")]
    public bool IsExport { get; init; }

    [JsonPropertyName("meters")]
    public required IReadOnlyList<Meter> Meters { get; init; }
}
