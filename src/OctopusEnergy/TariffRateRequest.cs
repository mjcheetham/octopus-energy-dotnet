namespace Mjcheetham.OctopusEnergy;

public sealed class TariffRateRequest
{
    /// <summary>The inclusive start of the requested period.</summary>
    public DateTimeOffset? PeriodFrom { get; init; }

    /// <summary>The exclusive end of the period; requires <see cref="PeriodFrom"/>.</summary>
    public DateTimeOffset? PeriodTo { get; init; }

    /// <summary>Results per page, from 1 to 1,500. Omit to use the API default.</summary>
    public int? PageSize { get; init; }
}
