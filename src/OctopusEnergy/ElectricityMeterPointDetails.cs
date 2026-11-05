using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

public sealed class ElectricityMeterPointDetails
{
    [JsonPropertyName("mpan")]
    public required string Mpan { get; init; }

    /// <summary>The electricity Grid Supply Point group identifier, such as "_A".</summary>
    [JsonPropertyName("gsp")]
    public required string Gsp { get; init; }

    [JsonPropertyName("profile_class")]
    public required int ProfileClass { get; init; }
}
