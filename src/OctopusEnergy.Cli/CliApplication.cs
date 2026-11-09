using System.CommandLine;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Text.Json;
using Mjcheetham.OctopusEnergy.Cli.Commands;

namespace Mjcheetham.OctopusEnergy.Cli;

public sealed class CliApplication : IDisposable
{
    private readonly bool _ownsConnection;
    private readonly Lazy<IConnection> _connection;
    private readonly IStdio _stdio;

    private bool _disposed;

    public CliApplication() : this(Stdio.CreateDefault()) { }

    public CliApplication(IConnection connection) : this(connection, Stdio.CreateDefault()) { }

    public CliApplication(IStdio stdio) : this(null, true, stdio) { }

    public CliApplication(IConnection connection, IStdio stdio) : this(connection, false, stdio) { }

    private CliApplication(IConnection? connection, bool ownsConnection, IStdio stdio)
    {
        ArgumentNullException.ThrowIfNull(stdio);

        _connection = new Lazy<IConnection>(() => connection ?? CreateConnection());
        _ownsConnection = ownsConnection;
        _stdio = stdio;
    }

    public async Task<int> RunAsync(string[] args, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(args);

        IConnection GetConnection() => _connection.Value;

        var root = new RootCommand("Query the Octopus Energy API.")
        {
            new AccountCommand(GetConnection, _stdio),
            new ProductCommand(GetConnection, _stdio),
            new TariffCommand(GetConnection, _stdio),
            new MeterPointCommand(GetConnection, _stdio),
            new UsageCommand(GetConnection, _stdio),
            new ApiCommand(GetConnection, _stdio)
        };

        ParseResult pr = root.Parse(args.Length == 0 ? ["--help"] : args);

        pr.InvocationConfiguration.Output = _stdio.Out.Profile.Out.Writer;
        pr.InvocationConfiguration.Error = _stdio.Err.Profile.Out.Writer;

        var error = pr.InvocationConfiguration.Error;

        if (pr.Errors.Count != 0)
        {
            foreach (var parseError in pr.Errors)
            {
                await error.WriteLineAsync(parseError.Message);
            }

            return 2;
        }

        pr.InvocationConfiguration.EnableDefaultExceptionHandler = false;

        try
        {
            return await pr.InvokeAsync(null, ct);
        }
        catch (OperationCanceledException)
        {
            await error.WriteLineAsync("The operation was cancelled.");
            return 130;
        }
        catch (AuthenticationException exception)
        {
            await error.WriteLineAsync(exception.Message);
            return 4;
        }
        catch (ApiException exception)
        {
            await error.WriteLineAsync(exception.Message);

            if (exception.ResponseBody.Length != 0)
            {
                await error.WriteLineAsync(exception.ResponseBody);
            }

            return 1;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            await error.WriteLineAsync(exception.Message);
            return 2;
        }
        catch (Exception exception) when
            (exception is HttpRequestException or IOException or UnauthorizedAccessException or JsonException)
        {
            await error.WriteLineAsync(exception.Message);
            return 1;
        }
    }

    private static IConnection CreateConnection()
    {
        string? apiKey = Environment.GetEnvironmentVariable("OCTOPUS_API_KEY");

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new AuthenticationException("Set OCTOPUS_API_KEY to authenticate with Octopus Energy.");
        }

        return new Connection(new ProductHeaderValue("octo-cli"), new Credentials(apiKey));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_ownsConnection && _connection is { IsValueCreated: true, Value: IDisposable disposable })
        {
            disposable.Dispose();
        }
    }
}
