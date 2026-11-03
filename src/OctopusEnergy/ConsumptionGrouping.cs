namespace Mjcheetham.OctopusEnergy;

public enum ConsumptionGrouping
{
    Hour,
    Day,
    Week,
    Month,
    Quarter,

    /// <summary>Unaggregated electricity readings; the group_by query parameter is omitted.</summary>
    HalfHourly
}
