# OctopusEnergy

A .NET 10 class library for the Octopus Energy REST API, initially focused on
electricity and gas consumption. The library has no NuGet dependencies.

The API follows Octokit's composition style: `OctopusClient` takes an
`IConnection`, then exposes `Accounts`, `Electricity.MeterPoints`,
`Electricity.Consumption`, and `Gas.Consumption` subclients. Client interfaces
support mocking without making HTTP requests.

## Disclaimer

This is an unofficial, independent project and is not affiliated with,
endorsed by, or sponsored by Octopus Energy. The Octopus Energy name,
logos, and trademarks, along with any third-party copyrighted material,
remain the property of their respective owners.

## Usage

```csharp
using System.Net.Http.Headers;
using Mjcheetham.OctopusEnergy;

var apiKey = Environment.GetEnvironmentVariable("OCTOPUS_API_KEY")
    ?? throw new InvalidOperationException("Set OCTOPUS_API_KEY.");

using var connection = new Connection(
    new ProductHeaderValue("my-energy-app"), new Credentials(apiKey));
var client = new OctopusClient(connection);

var request = new ConsumptionRequest
{
    PeriodFrom = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero),
    PeriodTo = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero),
    OrderBy = ConsumptionOrder.OldestFirst,
    GroupBy = ConsumptionGrouping.Day,
    PageSize = 1_000
};

var electricity = await client.Electricity.Consumption.GetAll(
    "YOUR_MPAN", "YOUR_ELECTRICITY_METER_SERIAL", request);

var gas = await client.Gas.Consumption.GetAll(
    "YOUR_MPRN", "YOUR_GAS_METER_SERIAL", request);

var page = await client.Electricity.Consumption.GetPage(
    "YOUR_MPAN", "YOUR_ELECTRICITY_METER_SERIAL", request, page: 2);
```

Reference `src/OctopusEnergy/OctopusEnergy.csproj` from your application.
All operations accept an optional `CancellationToken`. Like Octokit, asynchronous
operation names are `GetAll` and `GetPage`, without an `Async` suffix.

`GetAll` follows pagination links and buffers every matching reading.
`GetPage` returns only the requested page, with `Count`, `Next`, `Previous`,
and `Results`. Both preserve the server's ordering.

Omitting the request keeps the API defaults: half-hourly readings, newest first,
and 100 readings per page. Set a date range to bound the amount fetched.
`PeriodFrom` is inclusive; `PeriodTo` is exclusive and requires `PeriodFrom`.
The API can include intervals overlapping the requested range; the client does
not trim or prorate those readings. Page sizes must be between 1 and 25,000.

Consumption is returned unchanged as `decimal`: electricity is in kWh, SMETS1
gas is in kWh, and SMETS2 gas is in cubic metres. The endpoint does not identify
the gas unit, so the client does not assume or convert it. Timestamps use
`DateTimeOffset`, preserving UTC offsets across daylight-saving changes.
Grouping by hour, day, week, month, or quarter is performed by the server;
calendar boundaries use its local timezone, not necessarily UTC.

`ConsumptionGrouping.HalfHourly` explicitly requests unaggregated electricity
readings by omitting `group_by`. The creating consumption client validates this
choice: electricity accepts it; gas rejects it before sending a request.
Null continues to mean "use the API default" for either client.

### Account and meter inspection

Look up a known account number to find its properties, electricity MPANs, gas
MPRNs, and meter serial numbers:

```csharp
var account = await client.Accounts.Get("A-12345678");

foreach (var property in account.Properties)
{
    foreach (var meterPoint in property.ElectricityMeterPoints)
    {
        foreach (var meter in meterPoint.Meters)
        {
            Console.WriteLine($"{meterPoint.Mpan}: {meter.SerialNumber}");
        }
    }
}
```

`GasMeterPoints` provides the equivalent gas information via `Mprn` and `Meters`.
Electricity meter points expose `IsExport` so import and export MPANs can be
distinguished. Addresses and move-in/move-out timestamps identify the property.
All properties and meters returned by the API are retained, including former
properties and replaced meters; a serial number's presence does not imply it is
the current meter.

This uses `GET /v1/accounts/{account-number}/` with the same API key as consumption
queries. The REST API does not list account numbers: find yours on a bill or in
your account dashboard. Automatic account discovery through GraphQL is not
implemented.

Account numbers are normalized to uppercase using invariant casing, so
`a-12345678` and `A-12345678` work identically in the library and CLI.

### Electricity meter-point lookup

Look up metadata for a known electricity MPAN:

```csharp
var meterPoint = await client.Electricity.MeterPoints.Get("0012345678901");
Console.WriteLine($"{meterPoint.Mpan}: GSP {meterPoint.Gsp}, profile class {meterPoint.ProfileClass}");
```

This calls `GET /v1/electricity-meter-points/{mpan}/` and returns
`ElectricityMeterPointDetails`: the MPAN, electricity GSP group identifier
(`Gsp`, such as `_A`), and profile class. It does not return meter serials or
account ownership details; use `Accounts.Get` for the account's meters.
A missing lookup returns the API's error as `ApiException`.

The documented REST API has no corresponding standalone MPRN lookup, so
`Gas.MeterPoints` is not provided.

## Connections and errors

The default base address is `https://api.octopus.energy/v1/`. Supply another
trusted HTTPS base address as the optional constructor argument if needed.
`Connection` uses HTTP Basic authentication with the API key as the username
and an empty password. Credentials are applied per request, not to
`HttpClient.DefaultRequestHeaders`.

Every connection requires .NET's `ProductHeaderValue` to identify your
application, similar to Octokit's product header:

```csharp
using System.Net.Http.Headers;
using Mjcheetham.OctopusEnergy;

var userAgent = new ProductHeaderValue("my-energy-app", "1.0.0");
using var connection = new Connection(userAgent, new Credentials(apiKey));
var client = new OctopusClient(connection);
```

The product name is required; the version is optional. With a shared HTTP client,
use `new Connection(userAgent, httpClient, new Credentials(apiKey))`; the product
header is applied per request without changing that HTTP client's defaults.

To reuse an existing HTTP client, construct
`new Connection(userAgent, httpClient, new Credentials(apiKey))`. Disposing the
connection only disposes HTTP clients it created; `OctopusClient` does not own
its injected connection. The built-in transport disables redirects and rejects
pagination links outside its base address. When supplying an HTTP client,
configure its handler with `AllowAutoRedirect = false` as well.

Failed HTTP responses throw `ApiException`, exposing `StatusCode`, `RequestUri`,
and `ResponseBody`. Transport failures remain `HttpRequestException`, malformed
JSON remains `JsonException`, and cancellation remains `OperationCanceledException`.
There are no automatic retries.

`Connection.Send` supports arbitrary authenticated HTTP methods and raw text
bodies without deserializing the response. Typed `Get<T>` uses generated
metadata for library response types; unregistered types fail before sending a
request, rather than falling back to reflection.

## CLI

`src/OctopusEnergy.Cli` builds the NativeAOT executable `octo`, using
System.CommandLine. Set `OCTOPUS_API_KEY` in the environment; the CLI does not
store credentials or accept API keys on the command line. Its requests use the
user-agent `octo-cli`.

The CLI is also packaged as the .NET tool `Mjcheetham.OctopusEnergy.Cli`, with
command name `octo`. Installing its platform-selecting package requires the
.NET 10 SDK or later. Native packages are provided for macOS, Linux, and Windows
on x64 and ARM64; an `any` framework-dependent fallback requires the .NET 10
runtime on other supported architectures.

```sh
octo account view A-12345678
octo account view A-12345678 --output table
octo meter-point view --mpan 0012345678901
octo meter-point view --mpan 0012345678901 -o tsv
octo usage electricity YOUR_MPAN --serial YOUR_METER_SERIAL --output table
octo usage electricity YOUR_MPAN --serial YOUR_METER_SERIAL --group-by half-hourly
octo usage gas YOUR_MPRN --serial YOUR_METER_SERIAL --limit 48 --output tsv
octo usage electricity YOUR_MPAN --serial YOUR_METER_SERIAL \
    --from 2026-10-01 --to 2026-11-01 --group-by day --all --output json
octo api 'products/?is_green=true'
octo api graphql/ -X POST --input payload.json
printf '{"query":"YOUR_GRAPHQL_QUERY"}' | octo api graphql/ --input -
```

Usage defaults to at most 100 readings, newest first. `--limit` changes that
cap; `--all` fetches every matching page. Use `--oldest-first` to reverse the
ordering. Output defaults to JSON.
Dates and datetimes without an offset are interpreted as UTC; supplied offsets
are preserved. Calendar aggregation still uses the API's local timezone.

`account view --output table` groups meter points and serials by property, shows
electricity import/export direction, and includes move-out dates for former
properties. The default JSON output includes the modeled account details.

`meter-point view --mpan` looks up electricity metadata. The identifier flag makes
the fuel explicit; gas lookup via `--mprn` is not currently supported.

### Output formats

The typed commands accept `--output` or `-o` with one of:

| Format | Output |
| --- | --- |
| `json` | Default: structured JSON, including nested data. |
| `table` | The existing basic human-readable output with headings and labels. |
| `tsv` | Tab-separated data only, one item per line, without headers or labels. |

This replaces the previous `--json` switch. TSV column order is fixed:

| Command | TSV columns |
| --- | --- |
| `usage electricity` / `usage gas` | Interval start, interval end, consumption. |
| `meter-point view --mpan` | MPAN, GSP group, profile class. |
| `account view` | Account number, property ID, fuel, direction, meter point, serial. |

Account TSV contains one row per meter. A meter point with no meters has an empty
serial field; properties without meter points produce no rows. Gas direction is
an empty field. Empty results produce no TSV rows, not a status message.
Tabs and newlines inside text values become spaces so they cannot create extra
columns or rows. Dates retain their UTC offsets, and numbers use invariant
formatting.

The `api` command remains a raw-response escape hatch and does not accept
`--output`; its response body is not reformatted.

Like `gh api`, `api` prints the raw response and supports `-X/--method`,
repeatable `-H/--header`, and `--input` (a file or `-` for stdin).
The default method is GET, or POST when a body is supplied. Endpoints are
relative to `/v1/`; include trailing slashes where the API requires them.
Requests cannot escape the configured API origin/path or override its
Authorization/Host headers. Typed fields, automatic raw-API pagination, jq
filters, templates, and interactive credential storage are not implemented.

Exit codes are 0 for success, 1 for API/transport/IO errors, 2 for invalid input,
4 for missing credentials, and 130 for cancellation.

## NativeAOT

JSON handling uses System.Text.Json source-generated contexts, with no reflection
fallback. The library sets `IsAotCompatible` to `true` to enable AOT/trim
analyzers, and both the unit tests and CLI disable reflection-based JSON
serialization.

Publish the CLI for your platform using its NativeAOT toolchain:

```sh
dotnet publish src/OctopusEnergy.Cli -c Release
```

Run the executable from the publish directory printed by that command.

## Packaging

Build the `Mjcheetham.OctopusEnergy` library package and the
`Mjcheetham.OctopusEnergy.Cli` tool index from the repository root:

```sh
dotnet pack -c Release
```

Packages are written to `out/package/release/`. The library also produces a
`.snupkg` symbol package. Both packages include the README, MIT license, and
repository metadata; test projects are not packaged.

To supply a release version without editing the project:

```sh
dotnet pack -c Release -p:Version=0.1.0
```

### Tool packages

NativeAOT tool packages must be built separately on each target operating
system. For example, on an Apple Silicon Mac:

```sh
dotnet pack src/OctopusEnergy.Cli -c Release -r osx-arm64
```

Build the portable fallback without AOT:

```sh
dotnet pack src/OctopusEnergy.Cli -c Release -r any -p:PublishAot=false
```

After building the tool index and the package for your platform, install from
the local feed:

```sh
dotnet tool install --global Mjcheetham.OctopusEnergy.Cli \
    --add-source ./out/package/release
octo --help
```

The index advertises all six native RIDs and the `any` fallback. Before
publishing it, build every advertised package at the exact same version.
Publish the RID/fallback packages first and the index last; otherwise installs
on platforms with missing packages will fail instead of using the fallback.

### GitHub Actions

`.github/workflows/packages.yml` builds and install-tests each native package on
a matching hosted runner, tests the portable fallback, then assembles the tool
index and library packages. Download the combined `packages` artifact from the
workflow run. Packages are not automatically published to a feed.

The workflow runs on pull requests, pushes to `main`, `v*` tags, and manual
dispatch. Tags such as `v0.1.0` supply the package version; a manual version can
also be supplied. Other runs use a unique `0.0.0-ci.*` prerelease version.

## Development

The library, CLI, and test projects all live under `src`.

```sh
dotnet test octopus-energy.slnx
dotnet format octopus-energy.slnx --verify-no-changes --no-restore
```

Tests use Moq for interface behavior and an in-memory HTTP handler for REST
contracts. They do not require an API key or live meter.
The endpoint contract is based on the official
[REST API schema](https://api.octopus.energy/v1/schema/) and
[consumption guide](https://developer.oegb-kraken.energy/guides/rest/api-endpoints/#consumption-endpoints).
