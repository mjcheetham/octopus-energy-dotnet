using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

public sealed class Account
{
    [JsonPropertyName("number")]
    public required string Number { get; init; }

    [JsonPropertyName("properties")]
    public required IReadOnlyList<AccountProperty> Properties { get; init; }
}
