using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

public sealed class ConsumptionReading
{
    /// <summary>Raw consumption: electricity and SMETS1 gas in kWh; SMETS2 gas in cubic metres.</summary>
    [JsonPropertyName("consumption")]
    public required decimal Consumption { get; init; }

    [JsonPropertyName("interval_start")]
    public required DateTimeOffset IntervalStart { get; init; }

    [JsonPropertyName("interval_end")]
    public required DateTimeOffset IntervalEnd { get; init; }
}
