using Spectre.Console;

namespace Mjcheetham.OctopusEnergy.Cli;

public interface IStdio
{
    IAnsiConsole Out { get; }

    IAnsiConsole Err { get; }
}

public sealed record Stdio(IAnsiConsole Out, IAnsiConsole Err) : IStdio
{
    public static Stdio CreateDefault() => new(
        CreateConsole(Console.Out),
        CreateConsole(Console.Error));

    private static IAnsiConsole CreateConsole(TextWriter writer) =>
        AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(writer)
        });
}
