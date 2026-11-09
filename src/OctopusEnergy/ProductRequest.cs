namespace Mjcheetham.OctopusEnergy;

/// <summary>Optional catalogue filters. Null values preserve the API defaults.</summary>
public sealed class ProductRequest
{
    public bool? IsVariable { get; init; }

    public bool? IsGreen { get; init; }

    public bool? IsTracker { get; init; }

    public bool? IsPrepay { get; init; }

    public bool? IsBusiness { get; init; }

    public string? Brand { get; init; }

    /// <summary>Products available for new agreements at this time. Omit to use the current time.</summary>
    public DateTimeOffset? AvailableAt { get; init; }
}
