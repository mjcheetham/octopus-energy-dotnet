using System.CommandLine;
using System.Globalization;
using System.Text.Json;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class MeterPointViewCommand : Command
{
    private readonly Func<IConnection> _getConnection;
    private readonly Option<string> _mpan = new("--mpan")
    {
        Description = "Electricity meter point's MPAN.",
        Required = true
    };
    private readonly OutputOption _output = new();

    public MeterPointViewCommand(Func<IConnection> getConnection)
        : base("view", "Look up an electricity MPAN's GSP group and profile class.")
    {
        _getConnection = getConnection;

        Add(_mpan);
        Add(_output);
        SetAction(ExecuteAsync);
    }

    private async Task<int> ExecuteAsync(ParseResult pr, CancellationToken ct)
    {
        var client = new OctopusClient(_getConnection());
        ElectricityMeterPointDetails meterPoint = await client.Electricity.MeterPoints.Get(pr.GetValue(_mpan)!, ct);
        var output = pr.InvocationConfiguration.Output;
        OutputFormat outputFormat = pr.GetValue(_output);

        if (outputFormat == OutputFormat.Json)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(
                meterPoint, CliJsonSerializerContext.Default.ElectricityMeterPointDetails));
            return 0;
        }

        if (outputFormat == OutputFormat.Tsv)
        {
            await TsvWriter.WriteRowAsync(output, meterPoint.Mpan, meterPoint.Gsp,
                meterPoint.ProfileClass.ToString(CultureInfo.InvariantCulture));
            return 0;
        }

        await output.WriteLineAsync($"MPAN\t{meterPoint.Mpan}");
        await output.WriteLineAsync($"GSP GROUP\t{meterPoint.Gsp}");
        await output.WriteLineAsync($"PROFILE CLASS\t{meterPoint.ProfileClass.ToString(CultureInfo.InvariantCulture)}");
        return 0;
    }
}
