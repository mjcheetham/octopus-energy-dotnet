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
    private readonly Option<bool> _json = new("--json")
    {
        Description = "Print the meter-point details as JSON."
    };

    public MeterPointViewCommand(Func<IConnection> getConnection)
        : base("view", "Look up an electricity MPAN's GSP group and profile class.")
    {
        _getConnection = getConnection;

        Add(_mpan);
        Add(_json);
        SetAction(ExecuteAsync);
    }

    private async Task<int> ExecuteAsync(ParseResult pr, CancellationToken ct)
    {
        var client = new OctopusClient(_getConnection());
        ElectricityMeterPointDetails meterPoint = await client.Electricity.MeterPoints.Get(pr.GetValue(_mpan)!, ct);
        var output = pr.InvocationConfiguration.Output;

        if (pr.GetValue(_json))
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(
                meterPoint, CliJsonSerializerContext.Default.ElectricityMeterPointDetails));
            return 0;
        }

        await output.WriteLineAsync($"MPAN\t{meterPoint.Mpan}");
        await output.WriteLineAsync($"GSP GROUP\t{meterPoint.Gsp}");
        await output.WriteLineAsync($"PROFILE CLASS\t{meterPoint.ProfileClass.ToString(CultureInfo.InvariantCulture)}");
        return 0;
    }
}
