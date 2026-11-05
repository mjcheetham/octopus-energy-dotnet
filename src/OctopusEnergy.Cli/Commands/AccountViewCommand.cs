using System.CommandLine;
using System.Globalization;
using Mjcheetham.OctopusEnergy.Cli.Options;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class AccountViewCommand : OctopusCommand<AccountViewCommand.AccountMeterRow>
{
    private readonly Argument<string> _accountNumber = new("account-number")
    {
        Description = "Account number from your bill or dashboard, for example A-12345678."
    };

    public AccountViewCommand(Func<IConnection> getConnection, IStdio stdio)
        : base(getConnection, stdio, "view", "View a known account's properties, meter points, and meter serial numbers.")
    {
        Add(_accountNumber);
        AddOutputField("account_number", "ACCOUNT", row => row.AccountNumber);
        AddOutputField("property_id", "PROPERTY",
            row => row.PropertyId.ToString(CultureInfo.InvariantCulture), false);
        AddOutputField("address", "ADDRESS", row => row.Address);
        AddOutputField("fuel", "FUEL", row => row.Fuel);
        AddOutputField("direction", "DIRECTION", row => row.Direction);
        AddOutputField("meter_point", "METER POINT (MPAN/MPRN)", row => row.MeterPoint);
        AddOutputField("serial_number", "SERIAL", row => row.SerialNumber);
    }

    protected override async Task<int> ExecuteAsync(ParseResult pr, OutputFormat outputFormat, CancellationToken ct)
    {
        IOctopusClient client = CreateClient();
        Account account = await client.Accounts.Get(pr.GetValue(_accountNumber)!, ct);

        switch (outputFormat)
        {
            case OutputFormat.Json:
                await WriteJsonAsync(account, CliJsonSerializerContext.Default.Account);
                return 0;

            case OutputFormat.Table:
                await WriteTableAsync(pr, GetMeterRows(account));
                return 0;

            case OutputFormat.Tsv:
                await WriteTsvAsync(pr, GetMeterRows(account));
                return 0;
        }

        return 0;
    }

    private static IEnumerable<AccountMeterRow> GetMeterRows(Account account)
    {
        foreach (AccountProperty property in account.Properties)
        {
            foreach (ElectricityMeterPoint meterPoint in property.ElectricityMeterPoints)
            {
                foreach (string serial in meterPoint.Meters.Select(meter => meter.SerialNumber).DefaultIfEmpty(string.Empty))
                {
                    yield return new(
                        account.Number, property.Id, property.GetAddress(), "electricity",
                        meterPoint.IsExport ? "export" : "import", meterPoint.Mpan, serial);
                }
            }

            foreach (GasMeterPoint meterPoint in property.GasMeterPoints)
            {
                foreach (string serial in meterPoint.Meters.Select(meter => meter.SerialNumber).DefaultIfEmpty(string.Empty))
                {
                    yield return new(
                        account.Number, property.Id, property.GetAddress(), "gas",
                        null, meterPoint.Mprn, serial);
                }
            }
        }
    }

    internal sealed record AccountMeterRow(
        string AccountNumber,
        long PropertyId,
        string Address,
        string Fuel,
        string? Direction,
        string MeterPoint,
        string SerialNumber);
}
