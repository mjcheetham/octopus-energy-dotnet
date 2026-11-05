using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

public sealed class Meter
{
    [JsonPropertyName("serial_number")]
    public required string SerialNumber { get; init; }
}
