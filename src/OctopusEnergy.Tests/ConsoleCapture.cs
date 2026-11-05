using System.Globalization;
using Mjcheetham.OctopusEnergy.Cli;
using Spectre.Console;

namespace Mjcheetham.OctopusEnergy.Tests;

internal sealed class ConsoleCapture : IStdio, IDisposable
{
    private readonly TextReader? _originalInput;
    private readonly StringReader? _input;

    public ConsoleCapture(string? input = null)
    {
        Out = CreateConsole(Output);
        Err = CreateConsole(Error);

        if (input is not null)
        {
            _originalInput = Console.In;
            _input = new StringReader(input);
            Console.SetIn(_input);
        }
    }

    public StringWriter Output { get; } = new(CultureInfo.InvariantCulture);

    public StringWriter Error { get; } = new(CultureInfo.InvariantCulture);

    public IAnsiConsole Out { get; }

    public IAnsiConsole Err { get; }

    public string[][] GetTableRows() => Output.ToString().Split('\n')
        .Where(line => line.StartsWith('\u2502'))
        .Select(line => line.Split('\u2502')[1..^1].Select(cell => cell.Trim()).ToArray())
        .ToArray();

    public void Dispose()
    {
        if (_originalInput is not null)
        {
            Console.SetIn(_originalInput);
        }

        _input?.Dispose();
        Output.Dispose();
        Error.Dispose();
    }

    private static IAnsiConsole CreateConsole(TextWriter writer)
    {
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            Out = new AnsiConsoleOutput(writer)
        });
        console.Profile.Width = 160;
        console.Profile.Capabilities.Unicode = true;
        return console;
    }
}
