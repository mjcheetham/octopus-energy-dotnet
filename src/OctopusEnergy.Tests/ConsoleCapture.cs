using System.Globalization;

namespace Mjcheetham.OctopusEnergy.Tests;

internal sealed class ConsoleCapture : IDisposable
{
    private readonly TextReader _originalInput = Console.In;
    private readonly TextWriter _originalOutput = Console.Out;
    private readonly TextWriter _originalError = Console.Error;
    private readonly StringReader? _input;

    public ConsoleCapture(string? input = null)
    {
        Console.SetOut(Output);
        Console.SetError(Error);

        if (input is not null)
        {
            _input = new StringReader(input);
            Console.SetIn(_input);
        }
    }

    public StringWriter Output { get; } = new(CultureInfo.InvariantCulture);

    public StringWriter Error { get; } = new(CultureInfo.InvariantCulture);

    public void Dispose()
    {
        Console.SetIn(_originalInput);
        Console.SetOut(_originalOutput);
        Console.SetError(_originalError);
        _input?.Dispose();
        Output.Dispose();
        Error.Dispose();
    }
}
