using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Mjcheetham.OctopusEnergy;

public static partial class TariffCodeParser
{
    /// <summary>
    /// Extracts the product from a standard fuel-register-product-region tariff code.
    /// Returns false for unrecognised formats; does not verify that the tariff exists.
    /// </summary>
    public static bool TryGetProductCode(string? tariffCode, [NotNullWhen(true)] out string? productCode)
    {
        productCode = null;
        if (string.IsNullOrEmpty(tariffCode))
        {
            return false;
        }

        Match match = CodePattern().Match(tariffCode);
        if (!match.Success)
        {
            return false;
        }

        productCode = match.Groups["product"].Value;
        return true;
    }

    [GeneratedRegex(@"\A[EG]-[1-9][0-9]*R-(?<product>[A-Za-z0-9](?:[A-Za-z0-9_-]*[A-Za-z0-9])?)-[A-Z]\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
