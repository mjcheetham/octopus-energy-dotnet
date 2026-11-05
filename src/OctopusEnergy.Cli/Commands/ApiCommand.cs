using System.CommandLine;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class ApiCommand : Command
{
    private readonly Func<IConnection> _getConnection;
    private readonly IStdio _stdio;
    private readonly Argument<string> _endpoint = new("endpoint")
    {
        Description = "Endpoint relative to /v1/, or a URL within the API base address."
    };
    private readonly Option<string> _method = new("--method", "-X")
    {
        Description = "HTTP method (default: GET, or POST with --input)."
    };
    private readonly Option<string[]> _headers = new("--header", "-H")
    {
        Description = "Request header in name:value format; repeat for multiple headers."
    };
    private readonly Option<string> _bodyFile = new("--input")
    {
        Description = "File containing the raw request body; use - for stdin."
    };

    public ApiCommand(Func<IConnection> getConnection, IStdio stdio)
        : base("api", "Make an authenticated API request and print its response body.")
    {
        _getConnection = getConnection;
        _stdio = stdio;

        Arguments.Add(_endpoint);
        Options.Add(_method);
        Options.Add(_headers);
        Options.Add(_bodyFile);
        SetAction(ExecuteAsync);
    }

    private async Task<int> ExecuteAsync(ParseResult pr, CancellationToken ct)
    {
        var output = _stdio.Out.Profile.Out.Writer;
        var requestHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var header in pr.GetValue(_headers) ?? [])
        {
            var separator = header.IndexOf(':');

            if (separator <= 0)
            {
                throw new ArgumentException("Headers must use name:value format.");
            }

            requestHeaders[header[..separator].Trim()] = header[(separator + 1)..].Trim();
        }

        var file = pr.GetValue(_bodyFile);
        string? body = file switch
        {
            null => null,
            "-" => await Console.In.ReadToEndAsync(ct),
            _ => await File.ReadAllTextAsync(file, ct)
        };
        var requestMethod = new HttpMethod(
            (pr.GetValue(_method) ?? (body is null ? "GET" : "POST")).ToUpperInvariant());
        var uri = new Uri(pr.GetValue(_endpoint)!, UriKind.RelativeOrAbsolute);
        var responseBody = await _getConnection().Send(requestMethod, uri, body, requestHeaders, ct);
        await output.WriteAsync(responseBody);

        if (responseBody.Length != 0 && !responseBody.EndsWith('\n'))
        {
            await output.WriteLineAsync();
        }

        return 0;
    }
}
