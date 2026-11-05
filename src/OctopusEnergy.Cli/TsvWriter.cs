namespace Mjcheetham.OctopusEnergy.Cli;

internal static class TsvWriter
{
    public static Task WriteRowAsync(TextWriter output, params string?[] values)
    {
        return output.WriteLineAsync(string.Join('\t', values.Select(value =>
            value?.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ') ?? string.Empty)));
    }
}
