using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

/// <summary>Product metadata returned by catalogue and product lookup requests.</summary>
public sealed class Product
{
    [JsonPropertyName("code")]
    public required string Code { get; init; }

    /// <summary>The import/export direction, when included in the catalogue response.</summary>
    [JsonPropertyName("direction")]
    public string? Direction { get; init; }

    [JsonPropertyName("full_name")]
    public required string FullName { get; init; }

    [JsonPropertyName("display_name")]
    public required string DisplayName { get; init; }

    [JsonPropertyName("description")]
    public required string Description { get; init; }

    [JsonPropertyName("is_variable")]
    public bool IsVariable { get; init; }

    [JsonPropertyName("is_green")]
    public bool IsGreen { get; init; }

    [JsonPropertyName("is_tracker")]
    public bool IsTracker { get; init; }

    [JsonPropertyName("is_prepay")]
    public bool IsPrepay { get; init; }

    [JsonPropertyName("is_business")]
    public bool IsBusiness { get; init; }

    [JsonPropertyName("is_restricted")]
    public required bool IsRestricted { get; init; }

    /// <summary>The product term in months, when specified.</summary>
    [JsonPropertyName("term")]
    public int? Term { get; init; }

    [JsonPropertyName("available_from")]
    public required DateTimeOffset AvailableFrom { get; init; }

    [JsonPropertyName("available_to")]
    public DateTimeOffset? AvailableTo { get; init; }

    [JsonPropertyName("links")]
    public required IReadOnlyList<ApiLink> Links { get; init; }

    [JsonPropertyName("brand")]
    public required string Brand { get; init; }
}
