# OctopusEnergy

A .NET 10 class library for the Octopus Energy REST API, initially focused on
electricity and gas consumption. The library has no NuGet dependencies.

The API follows Octokit's composition style: `OctopusClient` takes an
`IConnection`, then exposes `Electricity.Consumption` and `Gas.Consumption`
subclients. Client interfaces support mocking without making HTTP requests.

## Disclaimer

This is an unofficial, independent project and is not affiliated with,
endorsed by, or sponsored by Octopus Energy. The Octopus Energy name,
logos, and trademarks, along with any third-party copyrighted material,
remain the property of their respective owners.

## Usage

```csharp
using Mjcheetham.OctopusEnergy;

var apiKey = Environment.GetEnvironmentVariable("OCTOPUS_API_KEY")
    ?? throw new InvalidOperationException("Set OCTOPUS_API_KEY.");

using var connection = new Connection(new Credentials(apiKey));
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

## Connections and errors

The default base address is `https://api.octopus.energy/v1/`. Supply another
trusted HTTPS base address as the optional constructor argument if needed.
`Connection` uses HTTP Basic authentication with the API key as the username
and an empty password. Credentials are applied per request, not to
`HttpClient.DefaultRequestHeaders`.

To reuse an existing HTTP client, construct
`new Connection(httpClient, new Credentials(apiKey))`. Disposing the connection
only disposes HTTP clients it created; `OctopusClient` does not own its
injected connection. The built-in transport disables redirects and rejects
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

## NativeAOT

JSON handling uses System.Text.Json source-generated contexts, with no reflection
fallback. The library sets `IsAotCompatible` to `true` to enable AOT/trim
analyzers. The unit tests disable reflection-based JSON serialization.

## Development

The library and its test project live under `src`.

```sh
dotnet test octopus-energy.slnx
dotnet format octopus-energy.slnx --verify-no-changes --no-restore
```

Tests use Moq for interface behavior and an in-memory HTTP handler for REST
contracts. They do not require an API key or live meter.
The endpoint contract is based on the official
[REST API schema](https://api.octopus.energy/v1/schema/) and
[consumption guide](https://developer.oegb-kraken.energy/guides/rest/api-endpoints/#consumption-endpoints).
