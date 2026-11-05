using System.CommandLine;

namespace Mjcheetham.OctopusEnergy.Cli.Options;

internal sealed record FieldDefinition<T>(
    string Name,
    string Header,
    Func<T, string?> Format,
    bool ShowByDefault);

internal class FieldsOption<T> : Option<string?>
{
    private readonly Dictionary<string, FieldDefinition<T>> _fields = new();

    public FieldsOption() : base("--fields")
    {
        Arity = ArgumentArity.ExactlyOne;
        UpdateDescription();
    }

    private void UpdateDescription()
    {
        string availableList = GetAvailableList();
        Description = "Comma-separated fields in display order for tsv and table output formats." +
                      Environment.NewLine +
                      $"Fields: {availableList}.";
    }

    private string GetAvailableList()
    {
        return _fields.Keys.Count == 0 ? "(none)" : string.Join(", ", _fields.Keys);
    }

    public void AddField(string name, string header, Func<T, string?> format, bool showByDefault = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        _fields.Add(name, new FieldDefinition<T>(name, header, format, showByDefault));
        UpdateDescription();
    }

    public void Validate(ParseResult pr)
    {
        IList<string> selected = GetValues(pr);
        Validate(selected);
    }

    public void Validate(IList<string>? names)
    {
        if (names is null || names.Count == 0)
        {
            return;
        }

        GetFields(names);
    }

    public IList<FieldDefinition<T>> GetFields(ParseResult pr)
    {
        IList<string> selected = GetValues(pr);
        return GetFields(selected);
    }

    public IList<FieldDefinition<T>> GetFields(IList<string> names)
    {
        if (names.Count == 0)
        {
            return _fields.Values.Where(x => x.ShowByDefault).ToList();
        }

        var fields = new List<FieldDefinition<T>>();
        foreach (string name in names)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Field names cannot be empty or whitespace.");
            }

            if (_fields.TryGetValue(name, out FieldDefinition<T>? column))
            {
                fields.Add(column);
            }
            else
            {
                throw new ArgumentException($"Unknown field '{name}'. Available fields: {GetAvailableList()}.");
            }
        }

        return fields;
    }

    private IList<string> GetValues(ParseResult pr) =>
        pr.GetValue(this)?.Split(',', StringSplitOptions.TrimEntries) ?? [];
}
