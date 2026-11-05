using System.CommandLine;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Text.Json;
using Mjcheetham.OctopusEnergy.Cli.Commands;

namespace Mjcheetham.OctopusEnergy.Cli;

public sealed class CliApplication : IDisposable
{
    private readonly bool _ownsConnection;
    private IConnection? _connection;

    private bool _disposed;

    public CliApplication() : this(null, true) { }

    public CliApplication(IConnection connection) : this(connection, false) { }

    private CliApplication(IConnection? connection, bool ownsConnection)
    {
        _connection = connection;
        _ownsConnection = ownsConnection;
    }

    public async Task<int> RunAsync(string[] args, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(args);

        var root = new RootCommand("Query the Octopus Energy API.")
        {
            new AccountCommand(GetConnection),
            new MeterPointCommand(GetConnection),
            new UsageCommand(GetConnection),
            new ApiCommand(GetConnection)
        };

        ParseResult pr = root.Parse(args.Length == 0 ? ["--help"] : args);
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

    private IConnection GetConnection()
    {
        if (_connection is not null)
        {
            return _connection;
        }

        string? apiKey = Environment.GetEnvironmentVariable("OCTOPUS_API_KEY");

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new AuthenticationException("Set OCTOPUS_API_KEY to authenticate with Octopus Energy.");
        }

        _connection = new Connection(new ProductHeaderValue("octo-cli"), new Credentials(apiKey));
        return _connection;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_ownsConnection && _connection is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
