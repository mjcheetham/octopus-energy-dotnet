using System.Globalization;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal abstract class ProductOutputCommand : OctopusCommand<Product>
{
    protected ProductOutputCommand(
        Func<IConnection> getConnection, IStdio stdio, string name, string description)
        : base(getConnection, stdio, name, description)
    {
        AddOutputField("code", "CODE", product => product.Code);
        AddOutputField("display_name", "NAME", product => product.DisplayName);
        AddOutputField("brand", "BRAND", product => product.Brand);
        AddOutputField("full_name", "FULL NAME", product => product.FullName, false);
        AddOutputField("description", "DESCRIPTION", product => product.Description, false);
        AddOutputField("direction", "DIRECTION", product => product.Direction, false);
        AddOutputField("is_variable", "VARIABLE", product => FormatBoolean(product.IsVariable), false);
        AddOutputField("is_green", "GREEN", product => FormatBoolean(product.IsGreen), false);
        AddOutputField("is_tracker", "TRACKER", product => FormatBoolean(product.IsTracker), false);
        AddOutputField("is_prepay", "PREPAY", product => FormatBoolean(product.IsPrepay), false);
        AddOutputField("is_business", "BUSINESS", product => FormatBoolean(product.IsBusiness), false);
        AddOutputField("is_restricted", "RESTRICTED", product => FormatBoolean(product.IsRestricted), false);
        AddOutputField("term", "TERM (MONTHS)", product => product.Term?.ToString(CultureInfo.InvariantCulture), false);
        AddOutputField("available_from", "AVAILABLE FROM",
            product => product.AvailableFrom.ToString("O", CultureInfo.InvariantCulture), false);
        AddOutputField("available_to", "AVAILABLE TO",
            product => product.AvailableTo?.ToString("O", CultureInfo.InvariantCulture), false);
    }

    private static string FormatBoolean(bool value) => value ? "true" : "false";
}
