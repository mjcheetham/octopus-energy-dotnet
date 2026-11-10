using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text.Json.Serialization.Metadata;
using Mjcheetham.OctopusEnergy.Cli.Options;
using Spectre.Console;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal abstract class OctopusCommand<T> : Command
{
    private readonly Func<IConnection> _getConnection;
    private readonly IStdio _stdio;
    private readonly OutputOption _outputOpt = new();
    private readonly FieldsOption<T> _fieldsOpt = new();

    protected OctopusCommand(
        Func<IConnection> getConnection,
        IStdio stdio,
        string name,
        string description
    ) : base(name, description)
    {
        _getConnection = getConnection;
        _stdio = stdio;
        Add(_outputOpt);
        Add(_fieldsOpt);
        SetAction(ExecuteInternalAsync);
    }

    private Task<int> ExecuteInternalAsync(ParseResult pr, CancellationToken ct)
    {
        OutputFormat outputFormat = GetOutputFormat(pr);
        if (outputFormat == OutputFormat.Json && !string.IsNullOrWhiteSpace(pr.GetValue(_fieldsOpt)))
        {
            throw new ArgumentException("Cannot specify --fields with JSON output format.");
        }

        _fieldsOpt.Validate(pr);
        return ExecuteAsync(pr, outputFormat, ct);
    }

    protected abstract Task<int> ExecuteAsync(ParseResult pr, OutputFormat outputFormat, CancellationToken ct);

    protected void AddOutputField(string name, string header, Func<T, string?> format, bool showByDefault = true) =>
        _fieldsOpt.AddField(name, header, format, showByDefault);

    protected IOctopusClient CreateClient() => new OctopusClient(_getConnection());

    private OutputFormat GetOutputFormat(ParseResult pr)
    {
        // If no output option was given, but the fields option was specified
        // we default to table output format.
        OptionResult? output = pr.GetResult(_outputOpt);
        if (output is null || output.Implicit)
        {
            string? fields = pr.GetValue(_fieldsOpt);
            if (fields is not null)
            {
                return OutputFormat.Table;
            }

            // Check for an environment variable override for the output format.
            string? envar = Environment.GetEnvironmentVariable("OCTOPUS_OUTPUT")?.Trim().ToLowerInvariant();

            return envar switch
            {
                null or "" or "json" => OutputFormat.Json,
                "table" => OutputFormat.Table,
                "tsv" => OutputFormat.Tsv,
                _ => throw new ArgumentException($"Unknown OCTOPUS_OUTPUT value '{envar}' - must be json, table, or tsv.")
            };
        }

        return pr.GetValue(_outputOpt);
    }

    protected Task WriteJsonAsync<TJson>(TJson value, JsonTypeInfo<TJson> typeInfo) =>
        _stdio.Out.Profile.Out.Writer.WriteJsonAsync(value, typeInfo);

    protected Task WriteTableAsync(ParseResult pr, IEnumerable<T> rows)
    {
        IList<FieldDefinition<T>> fields = _fieldsOpt.GetFields(pr);

        var table = new Table();

        foreach (FieldDefinition<T> field in fields)
        {
            table.AddColumn(field.Header);
        }

        foreach (T row in rows)
        {
            table.AddRow(fields.Select(field => new Text(field.Format(row) ?? "-")).ToArray());
        }

        _stdio.Out.Write(table);
        return Task.CompletedTask;
    }

    protected async Task WriteTsvAsync(ParseResult pr, IEnumerable<T> rows)
    {
        TextWriter writer = _stdio.Out.Profile.Out.Writer;

        IList<FieldDefinition<T>> fields = _fieldsOpt.GetFields(pr);
        foreach (T row in rows)
        {
            await writer.WriteTsvAsync(fields.Select(x => x.Format(row)));
        }
    }
}
