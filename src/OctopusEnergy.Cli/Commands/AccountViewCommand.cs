using System.CommandLine;
using System.Globalization;
using System.Text.Json;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class AccountViewCommand : Command
{
    private readonly Func<IConnection> _getConnection;
    private readonly Argument<string> _accountNumber = new("account-number")
    {
        Description = "Account number from your bill or dashboard, for example A-12345678."
    };
    private readonly OutputOption _output = new();

    public AccountViewCommand(Func<IConnection> getConnection)
        : base("view", "View a known account's properties, meter points, and meter serial numbers.")
    {
        _getConnection = getConnection;

        Add(_accountNumber);
        Add(_output);
        SetAction(ExecuteAsync);
    }

    private async Task<int> ExecuteAsync(ParseResult pr, CancellationToken ct)
    {
        var client = new OctopusClient(_getConnection());
        Account account = await client.Accounts.Get(pr.GetValue(_accountNumber)!, ct);
        var output = pr.InvocationConfiguration.Output;
        OutputFormat outputFormat = pr.GetValue(_output);

        if (outputFormat == OutputFormat.Json)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(account, CliJsonSerializerContext.Default.Account));
            return 0;
        }

        if (outputFormat == OutputFormat.Tsv)
        {
            foreach (AccountProperty property in account.Properties)
            {
                foreach (ElectricityMeterPoint meterPoint in property.ElectricityMeterPoints)
                {
                    await WriteTsvMeterPointAsync(output, account.Number, property.Id,
                        "electricity", meterPoint.IsExport ? "export" : "import", meterPoint.Mpan, meterPoint.Meters);
                }

                foreach (GasMeterPoint meterPoint in property.GasMeterPoints)
                {
                    await WriteTsvMeterPointAsync(output, account.Number, property.Id,
                        "gas", null, meterPoint.Mprn, meterPoint.Meters);
                }
            }

            return 0;
        }

        await output.WriteLineAsync($"ACCOUNT\t{account.Number}");

        if (account.Properties.Count == 0)
        {
            await output.WriteLineAsync("No properties found.");
            return 0;
        }

        foreach (AccountProperty property in account.Properties)
        {
            string address = string.Join(", ", new[]
            {
                property.AddressLine1, property.AddressLine2, property.AddressLine3,
                property.Town, property.County, property.Postcode
            }.Where(value => !string.IsNullOrWhiteSpace(value)));
            await output.WriteLineAsync();
            await output.WriteLineAsync($"PROPERTY\t{property.Id.ToString(CultureInfo.InvariantCulture)}\t{address}");

            if (property.MovedInAt is { } movedIn)
            {
                await output.WriteLineAsync($"MOVED IN\t{movedIn.ToString("O", CultureInfo.InvariantCulture)}");
            }

            if (property.MovedOutAt is { } movedOut)
            {
                await output.WriteLineAsync($"MOVED OUT\t{movedOut.ToString("O", CultureInfo.InvariantCulture)}");
            }

            if (property.ElectricityMeterPoints.Count == 0 && property.GasMeterPoints.Count == 0)
            {
                await output.WriteLineAsync("No meter points found.");
                continue;
            }

            await output.WriteLineAsync("FUEL\tDIRECTION\tMETER POINT (MPAN/MPRN)\tSERIAL");

            foreach (ElectricityMeterPoint meterPoint in property.ElectricityMeterPoints)
            {
                await WriteMeterPointAsync(output, "electricity", meterPoint.IsExport ? "export" : "import",
                    meterPoint.Mpan, meterPoint.Meters);
            }

            foreach (GasMeterPoint meterPoint in property.GasMeterPoints)
            {
                await WriteMeterPointAsync(output, "gas", "-", meterPoint.Mprn, meterPoint.Meters);
            }
        }

        return 0;
    }

    private static async Task WriteMeterPointAsync(
        TextWriter output, string fuel, string direction, string meterPoint, IReadOnlyList<Meter> meters)
    {
        if (meters.Count == 0)
        {
            await output.WriteLineAsync($"{fuel}\t{direction}\t{meterPoint}\t(no meters)");
            return;
        }

        foreach (Meter meter in meters)
        {
            await output.WriteLineAsync($"{fuel}\t{direction}\t{meterPoint}\t{meter.SerialNumber}");
        }
    }

    private static async Task WriteTsvMeterPointAsync(
        TextWriter output,
        string accountNumber,
        long propertyId,
        string fuel,
        string? direction,
        string meterPoint,
        IReadOnlyList<Meter> meters)
    {
        IEnumerable<string> serials = meters.Count == 0 ? [string.Empty] : meters.Select(meter => meter.SerialNumber);

        foreach (string serial in serials)
        {
            await TsvWriter.WriteRowAsync(output, accountNumber, propertyId.ToString(CultureInfo.InvariantCulture),
                fuel, direction, meterPoint, serial);
        }
    }
}
