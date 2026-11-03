namespace Mjcheetham.OctopusEnergy;

public sealed class ConsumptionRequest
{
    /// <summary>The inclusive start of the requested range.</summary>
    public DateTimeOffset? PeriodFrom { get; init; }

    /// <summary>The exclusive end of the range; requires <see cref="PeriodFrom"/>.</summary>
    public DateTimeOffset? PeriodTo { get; init; }

    /// <summary>Results per page, from 1 to 25,000. Omit to use the API default.</summary>
    public int? PageSize { get; init; }

    public ConsumptionOrder? OrderBy { get; init; }

    /// <summary>
    /// Aggregation in the server's local timezone. Null keeps the API default;
    /// <see cref="ConsumptionGrouping.HalfHourly"/> explicitly selects unaggregated electricity readings.
    /// </summary>
    public ConsumptionGrouping? GroupBy { get; init; }
}
