using System.CommandLine;
using System.Globalization;
using Mjcheetham.OctopusEnergy.Cli.Options;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class MeterPointViewCommand : OctopusCommand<ElectricityMeterPointDetails>
{
    private readonly Option<string> _mpan = new("--mpan")
    {
        Description = "Electricity meter point's MPAN.",
        Required = true
    };

    public MeterPointViewCommand(Func<IConnection> getConnection, IStdio stdio)
        : base(getConnection, stdio, "view", "Look up an electricity MPAN's GSP group and profile class.")
    {
        Add(_mpan);
        AddOutputField("mpan", "MPAN", meterPoint => meterPoint.Mpan);
        AddOutputField("gsp", "GSP GROUP", meterPoint => meterPoint.Gsp);
        AddOutputField("profile_class", "PROFILE CLASS",
            meterPoint => meterPoint.ProfileClass.ToString(CultureInfo.InvariantCulture));
    }

    protected override async Task<int> ExecuteAsync(ParseResult pr, OutputFormat outputFormat, CancellationToken ct)
    {
        IOctopusClient client = CreateClient();
        ElectricityMeterPointDetails meterPoint = await client.Electricity.MeterPoints.Get(pr.GetValue(_mpan)!, ct);

        switch (outputFormat)
        {
            case OutputFormat.Json:
                await WriteJsonAsync(meterPoint, CliJsonSerializerContext.Default.ElectricityMeterPointDetails);
                return 0;

            case OutputFormat.Table:
                await WriteTableAsync(pr, [meterPoint]);
                return 0;

            case OutputFormat.Tsv:
                await WriteTsvAsync(pr, [meterPoint]);
                return 0;
        }

        return 0;
    }
}
