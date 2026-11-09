using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

public sealed class ApiLink
{
    [JsonPropertyName("href")]
    public required Uri Href { get; init; }

    [JsonPropertyName("method")]
    public required string Method { get; init; }

    [JsonPropertyName("rel")]
    public required string Rel { get; init; }
}
