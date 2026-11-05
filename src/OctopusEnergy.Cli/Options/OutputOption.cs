using System.CommandLine;

namespace Mjcheetham.OctopusEnergy.Cli.Options;

internal enum OutputFormat
{
    Json,
    Table,
    Tsv
}

internal sealed class OutputOption : Option<OutputFormat>
{
    public OutputOption() : base("--output", "-o")
    {
        Description = "Output format: json, table, or tsv.";
        HelpName = "format";
        DefaultValueFactory = _ => OutputFormat.Json;
        AcceptOnlyFromAmong("json", "table", "tsv");
    }
}
