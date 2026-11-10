using System.CommandLine;
using System.Globalization;
using System.Text.Json.Serialization;
using Mjcheetham.OctopusEnergy.Cli.Options;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class AccountAgreementsCommand : OctopusCommand<AccountAgreementsCommand.AccountAgreementRow>
{
    private readonly Argument<string> _accountNumber = new("account-number")
    {
        Description = "Account number from your bill or dashboard."
    };
    private readonly Option<string> _at = new("--at")
    {
        Description = "Agreements active at an ISO 8601 datetime or date (UTC); defaults to now."
    };
    private readonly Option<bool> _all = new("--all")
    {
        Description = "Include all returned agreement history and scheduled entries, including former properties."
    };

    public AccountAgreementsCommand(Func<IConnection> getConnection, IStdio stdio)
        : base(getConnection, stdio, "agreements", "View the account's current tariff agreements.")
    {
        Add(_accountNumber);
        Add(_at);
        Add(_all);

        AddOutputField("fuel", "FUEL", row => row.Fuel);
        AddOutputField("direction", "DIRECTION", row => row.Direction);
        AddOutputField("meter_point", "METER POINT", row => row.MeterPoint);
        AddOutputField("tariff_code", "TARIFF", row => row.TariffCode);
        AddOutputField("product_code", "PRODUCT", row => row.ProductCode, false);
        AddOutputField("valid_from", "FROM", row => row.ValidFrom.ToString("O", CultureInfo.InvariantCulture), false);
        AddOutputField("valid_to", "TO", row => row.ValidTo?.ToString("O", CultureInfo.InvariantCulture), false);
        AddOutputField("address", "ADDRESS", row => row.Address, false);
        AddOutputField("property_id", "PROPERTY", row => row.PropertyId.ToString(CultureInfo.InvariantCulture), false);
        AddOutputField("account_number", "ACCOUNT", row => row.AccountNumber, false);
    }

    protected override async Task<int> ExecuteAsync(ParseResult pr, OutputFormat outputFormat, CancellationToken ct)
    {
        bool includeAll = pr.GetValue(_all);
        string? atValue = pr.GetValue(_at);
        if (includeAll && atValue is not null)
        {
            throw new ArgumentException("--all and --at cannot be combined.");
        }

        DateTimeOffset at = ParseAt(atValue);
        Account account = await CreateClient().Accounts.Get(pr.GetValue(_accountNumber)!, ct);
        IReadOnlyList<AccountAgreementRow> rows = GetAgreementRows(account, includeAll, at).ToArray();

        switch (outputFormat)
        {
            case OutputFormat.Json:
                await WriteJsonAsync(rows, CliJsonSerializerContext.Default.AccountAgreements);
                return 0;
            case OutputFormat.Table:
                await WriteTableAsync(pr, rows);
                return 0;
            case OutputFormat.Tsv:
                await WriteTsvAsync(pr, rows);
                return 0;
        }

        return 0;
    }

    private static IEnumerable<AccountAgreementRow> GetAgreementRows(
        Account account, bool includeAll, DateTimeOffset at)
    {
        foreach (AccountProperty property in account.Properties)
        {
            if (!includeAll && !IsActive(property.MovedInAt, property.MovedOutAt, at))
            {
                continue;
            }

            foreach (ElectricityMeterPoint point in property.ElectricityMeterPoints)
            {
                foreach (TariffAgreement agreement in point.Agreements)
                {
                    if (includeAll || IsActive(agreement.ValidFrom, agreement.ValidTo, at))
                    {
                        yield return new(
                            account.Number, property.Id, property.GetAddress(), "electricity",
                            point.IsExport ? "export" : "import", point.Mpan,
                            agreement.TariffCode, agreement.ProductCode, agreement.ValidFrom, agreement.ValidTo);
                    }
                }
            }

            foreach (GasMeterPoint point in property.GasMeterPoints)
            {
                foreach (TariffAgreement agreement in point.Agreements)
                {
                    if (includeAll || IsActive(agreement.ValidFrom, agreement.ValidTo, at))
                    {
                        yield return new(
                            account.Number, property.Id, property.GetAddress(), "gas", null,
                            point.Mprn, agreement.TariffCode, agreement.ProductCode, agreement.ValidFrom, agreement.ValidTo);
                    }
                }
            }
        }
    }

    private static bool IsActive(DateTimeOffset? from, DateTimeOffset? to, DateTimeOffset at) =>
        (from is null || from.Value <= at) && (to is null || at < to.Value);

    private static DateTimeOffset ParseAt(string? value)
    {
        if (value is null)
        {
            return DateTimeOffset.UtcNow;
        }

        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
        {
            return at;
        }

        throw new ArgumentException("--at must be a date or ISO 8601 datetime.");
    }

    internal sealed record AccountAgreementRow(
        [property: JsonPropertyName("account_number")] string AccountNumber,
        [property: JsonPropertyName("property_id")] long PropertyId,
        [property: JsonPropertyName("address")] string Address,
        [property: JsonPropertyName("fuel")] string Fuel,
        [property: JsonPropertyName("direction")] string? Direction,
        [property: JsonPropertyName("meter_point")] string MeterPoint,
        [property: JsonPropertyName("tariff_code")] string TariffCode,
        [property: JsonPropertyName("product_code")] string? ProductCode,
        [property: JsonPropertyName("valid_from")] DateTimeOffset ValidFrom,
        [property: JsonPropertyName("valid_to")] DateTimeOffset? ValidTo);
}
