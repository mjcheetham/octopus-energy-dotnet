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
        Description = "Output format: json, table, or tsv. Defaults to OCTOPUS_OUTPUT or json.";
        HelpName = "format";
        AcceptOnlyFromAmong("json", "table", "tsv");
    }
}
