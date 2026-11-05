#!/usr/bin/env dotnet
#:project ../src/OctopusEnergy/OctopusEnergy.csproj
#:package Spectre.Console

using System.Net.Http.Headers;
using Spectre.Console;
using Mjcheetham.OctopusEnergy;

var credentials = new Credentials(
    Environment.GetEnvironmentVariable("OCTOPUS_API_KEY") ??
    throw new Exception("Environment variable 'OCTOPUS_API_KEY' is not set."));

using var connection = new Connection(new ProductHeaderValue("octo-example"), credentials);
var octopus = new OctopusClient(connection);

var account = await octopus.Accounts.Get(
    Environment.GetEnvironmentVariable("OCTOPUS_ACCOUNT") ??
    throw new Exception("Environment variable 'OCTOPUS_ACCOUNT' is not set."));
AnsiConsole.MarkupLineInterpolated($"[bold]Account:[/] {account.Number}");

var property = account.Properties.OrderByDescending(x => x.MovedOutAt).FirstOrDefault();
if (property is null)
{
    AnsiConsole.MarkupLine("[red]No properties found.[/]");
    return;
}
AnsiConsole.MarkupLineInterpolated($"[bold]Property:[/] {property.AddressLine1}, {property.Postcode}");

var meterPoint = property.ElectricityMeterPoints.FirstOrDefault(x => !x.IsExport);
if (meterPoint is null)
{
    AnsiConsole.MarkupLine("[red]No MPAN found.[/]");
    return;
}
AnsiConsole.MarkupLineInterpolated($"[bold]MPAN:[/] {meterPoint.Mpan}");

var meter = meterPoint.Meters.LastOrDefault();
if (meter is null)
{
    AnsiConsole.MarkupLine("[red]No electricity meter found.[/]");
    return;
}
AnsiConsole.MarkupLineInterpolated($"[bold]Meter Serial Number:[/] {meter.SerialNumber}");

var end = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
var req = new ConsumptionRequest
{
    GroupBy = ConsumptionGrouping.Month,
    OrderBy = ConsumptionOrder.NewestFirst,
    PeriodFrom = end.AddYears(-1),
    PeriodTo = end
};

IReadOnlyList<ConsumptionReading> res = await octopus.Electricity.Consumption.GetAll(
    meterPoint.Mpan, meter.SerialNumber, req);

if (res.Count == 0)
{
    AnsiConsole.MarkupLine("[red]No consumption readings found.[/]");
    return;
}

var chart = new BarChart()
    .Width(80)
    .Label("[bold]Consumption (kWh)[/]")
    .CenterLabel();

foreach (ConsumptionReading reading in res)
{
    chart.AddItem(
        $"{reading.IntervalStart.Month:D2}/{reading.IntervalStart.Year}",
        (double)reading.Consumption,
        Color.Green);
}

AnsiConsole.Write(chart);
