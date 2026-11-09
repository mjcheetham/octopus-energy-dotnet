using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

public sealed class GasMeterPoint
{
    [JsonPropertyName("mprn")]
    public required string Mprn { get; init; }

    [JsonPropertyName("meters")]
    public required IReadOnlyList<Meter> Meters { get; init; }

    /// <summary>Agreement history, including any historical or scheduled tariffs returned by the API.</summary>
    [JsonPropertyName("agreements")]
    public IReadOnlyList<TariffAgreement> Agreements
    {
        get => field ?? [];
        init;
    }
}
