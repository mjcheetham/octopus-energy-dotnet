using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

public sealed class ApiPage<T>
{
    [JsonPropertyName("count")]
    public required int Count { get; init; }

    [JsonPropertyName("next")]
    public Uri? Next { get; init; }

    [JsonPropertyName("previous")]
    public Uri? Previous { get; init; }

    [JsonPropertyName("results")]
    public required IReadOnlyList<T> Results { get; init; }
}
