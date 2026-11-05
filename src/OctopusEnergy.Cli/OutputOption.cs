using System.CommandLine;

namespace Mjcheetham.OctopusEnergy.Cli;

internal sealed class OutputOption : Option<OutputFormat>
{
    public OutputOption() : base("--output", "-o")
    {
        Description = "Output format: json, table, or tsv.";
        DefaultValueFactory = _ => OutputFormat.Json;
        AcceptOnlyFromAmong("json", "table", "tsv");
    }
}
