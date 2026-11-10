# OctopusEnergy

A .NET 10 library and `octo` command-line tool for the Octopus Energy REST API.
Read account and meter details, look up electricity meter-point metadata, and
query electricity and gas consumption.

## Disclaimer

This is an unofficial, independent project and is not affiliated with,
endorsed by, or sponsored by Octopus Energy. The Octopus Energy name,
logos, and trademarks, along with any third-party copyrighted material,
remain the property of their respective owners.

## Installation

The packages are `Mjcheetham.OctopusEnergy` for the library and
`Mjcheetham.OctopusEnergy.Cli` for the `octo` .NET tool.

Download the combined `packages` artifact from a successful
[package build](https://github.com/mjcheetham/octopus-energy-dotnet/actions/workflows/packages.yml)
and extract its `.nupkg` files into a local directory. Install the package you
need from that directory:

```sh
dotnet add package Mjcheetham.OctopusEnergy --source /path/to/packages --prerelease
dotnet tool install --global Mjcheetham.OctopusEnergy.Cli \
    --add-source /path/to/packages --prerelease
```

Installing the CLI requires the .NET 10 SDK or later. Native packages support
macOS, Linux, and Windows on x64 and ARM64; the portable fallback requires the
.NET 10 runtime.

## Library usage

Create a connection with your API key and a product header identifying your
application:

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

All operations accept an optional `CancellationToken`.

`GetAll` follows pagination links and buffers every matching reading.
`GetPage` returns only the requested page, with `Count`, `Next`, `Previous`,
and `Results`. Both preserve the server's ordering.

Omitting the request keeps the API defaults: half-hourly readings, newest first,
and 100 readings per page. Set a date range to bound the amount fetched.
`PeriodFrom` is inclusive; `PeriodTo` is exclusive and requires `PeriodFrom`.
The API can include intervals overlapping the requested range; the client does
not trim or prorate those readings.

Consumption is returned unchanged as `decimal`: electricity is in kWh, SMETS1
gas is in kWh, and SMETS2 gas is in cubic metres. The endpoint does not identify
the gas unit, so the client does not assume or convert it. Timestamps use
`DateTimeOffset`, preserving UTC offsets across daylight-saving changes.
Grouping by hour, day, week, month, or quarter is performed by the server;
calendar boundaries use its local timezone, not necessarily UTC.

`ConsumptionGrouping.HalfHourly` is supported only for electricity.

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

Both meter-point types expose `Agreements`, containing tariff codes and their
validity windows. `ProductCode` is derived from standard tariff codes and is
null when a code's format is not recognised.

Find your account number on a bill or in your account dashboard. Account
numbers are case-insensitive.

### Electricity meter-point lookup

Look up metadata for a known electricity MPAN:

```csharp
var meterPoint = await client.Electricity.MeterPoints.Get("0012345678901");
Console.WriteLine($"{meterPoint.Mpan}: GSP {meterPoint.Gsp}, profile class {meterPoint.ProfileClass}");
```

The result includes the GSP group identifier (`Gsp`, such as `_A`) and profile
class. For meter serials and account details, use `Accounts.Get`. Standalone
gas meter-point lookup is not available.

### Product discovery

List available products or look up a product code returned by the catalogue:

```csharp
var products = await client.Products.GetAll(new ProductRequest { IsVariable = false });
var productPage = await client.Products.GetPage();
var product = await client.Products.Get("YOUR_PRODUCT_CODE");
Console.WriteLine($"{product.Code}: {product.DisplayName}");
```

`GetAll` follows pagination; `GetPage` returns a single page. Without filters,
the API lists products currently available for new agreements. Set
`ProductRequest.AvailableAt` to browse products available at another time.
Lookup returns product metadata. To discover the tariff codes available for a
product, including region, fuel, register type, and payment method:

```csharp
var tariffs = await client.Products.GetTariffs("YOUR_PRODUCT_CODE");
foreach (var tariff in tariffs)
{
    Console.WriteLine($"{tariff.Code}: {tariff.Fuel}, {tariff.GspGroup}, {tariff.PaymentMethod}");
}
```

`GetTariffs` returns all options from one product lookup. Choose the option
matching your meter's GSP group and payment method, then use its product and
tariff codes to fetch pricing. Catalogue listing does not fetch these options
automatically.

### Tariff pricing

Fetch unit-rate and standing-charge histories for known product and tariff
codes:

```csharp
var rateRequest = new TariffRateRequest
{
    PeriodFrom = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero),
    PeriodTo = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero)
};

var unitRates = await client.Electricity.Tariffs.StandardUnitRates.GetAll(
    "YOUR_PRODUCT_CODE", "YOUR_TARIFF_CODE", rateRequest);
var standingCharges = await client.Electricity.Tariffs.StandingCharges.GetAll(
    "YOUR_PRODUCT_CODE", "YOUR_TARIFF_CODE", rateRequest);
```

`Gas.Tariffs` provides standard unit rates and standing charges too.
Electricity also supports day/night and EV-device peak/off-peak unit rates.
Use `GetPage` instead of `GetAll` to fetch a single page.

Prices are unchanged `decimal` values in pence per kWh for unit rates and pence
per day for standing charges. Both VAT-exclusive and VAT-inclusive values are
returned; the library does not calculate VAT or bill totals. Validity dates
can be null, and payment-method labels are preserved as returned by the API.
`PeriodTo` requires `PeriodFrom`; `PageSize` can be between 1 and 1,500.

### Connections and errors

The default base address is `https://api.octopus.energy/v1/`. A product name is
required when creating a connection; its version is optional.

To reuse an existing HTTP client, use
`new Connection(userAgent, httpClient, new Credentials(apiKey))` and configure
its handler with `AllowAutoRedirect = false`. Disposing a connection only
disposes HTTP clients it created. `OctopusClient` does not dispose its
connection, so keep the connection alive while using the client.

Failed HTTP responses throw `ApiException`, exposing `StatusCode`, `RequestUri`,
and `ResponseBody`. Transport failures remain `HttpRequestException`, malformed
JSON remains `JsonException`, and cancellation remains `OperationCanceledException`.
There are no automatic retries.

For endpoints not covered by the typed clients, `Connection.Send` sends an
authenticated request and returns the raw response body.

See the official
[consumption guide](https://developer.oegb-kraken.energy/guides/rest/api-endpoints/#consumption-endpoints)
for more about the API's consumption data.

## CLI usage

Set `OCTOPUS_API_KEY` to your API key, then run `octo`. The CLI does not store
credentials or accept API keys as command-line arguments.

`electricity` can be shortened to `elec` in both usage and tariff commands.

```sh
export OCTOPUS_API_KEY="YOUR_API_KEY"

octo account view A-12345678 --output table
octo account agreements A-12345678 --output table
octo product list --variable false --output table
octo product view YOUR_PRODUCT_CODE
octo product tariffs YOUR_PRODUCT_CODE --gsp _A --output table
octo tariff elec YOUR_TARIFF_CODE \
    --from 2026-10-01 --to 2026-11-01 --output table
octo tariff gas YOUR_TARIFF_CODE --type standing --output table
octo meter-point view --mpan 0012345678901
octo usage electricity YOUR_MPAN --serial YOUR_METER_SERIAL --limit 48 --output table
octo usage gas YOUR_MPRN --serial YOUR_METER_SERIAL \
    --from 2026-10-01 --to 2026-11-01 --group-by day --all
octo api 'products/?is_green=true'
```

Product listings, tariff prices, and consumption queries return at most 100
results by default.
Use `--limit` to change the cap or `--all` to fetch every matching page.
Consumption is newest first; use `--oldest-first` to reverse its order.
Dates without an offset are interpreted as UTC.

`account agreements` shows current tariff agreements per meter point. Use
`--at` for a historical or future snapshot, or `--all` for complete history,
including scheduled agreements and former properties. These options cannot
be combined.

Agreement JSON includes a derived `product_code` when the tariff code uses
the standard format.

`product tariffs` returns all options for one product. Use `--gsp` and
`--fuel` to narrow the results, then choose the register type and payment
method matching your meter.

Tariff commands show standard unit rates by default. Use `--type standing` for
standing charges; command help lists the other rate types available for each
fuel. Unit rates are pence per kWh, and standing charges are pence per day.
Product codes are inferred from standard tariff codes. If inference fails,
an explicit `--product PRODUCT_CODE` is required.

Output defaults to JSON. Set `OCTOPUS_OUTPUT` to `json`, `table`, or `tsv`
(case-insensitive) to change the default:

```sh
export OCTOPUS_OUTPUT=table
```

Add the export to your shell startup file to keep it between sessions.
`--output` / `-o` overrides the environment default. `--fields` selects columns
for table or TSV output and implies table output when no explicit `--output`
is supplied, regardless of `OCTOPUS_OUTPUT`.

Use command help to discover available options and fields:

```sh
octo --help
octo account view --help
octo account agreements --help
octo product list --help
octo product tariffs --help
octo tariff electricity --help
octo usage electricity --help
octo api --help
```

The `api` command prints the raw response body. For example, send a request
body from a file, or use `--input -` to read it from stdin:

```sh
octo api graphql/ -X POST --input payload.json
```

Exit codes are 0 for success, 1 for API/transport/IO errors, 2 for invalid input,
4 for missing credentials, and 130 for cancellation.
