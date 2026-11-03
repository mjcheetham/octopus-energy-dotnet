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

var end = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
var mpan = Environment.GetEnvironmentVariable("ELEC_MPAN") ??
    throw new Exception("Environment variable 'ELEC_MPAN' is not set.");
var serial = Environment.GetEnvironmentVariable("ELEC_SERIAL") ??
    throw new Exception("Environment variable 'ELEC_SERIAL' is not set.");
var req = new ConsumptionRequest
{
    GroupBy = ConsumptionGrouping.Month,
    OrderBy = ConsumptionOrder.NewestFirst,
    PeriodFrom = end.AddYears(-1),
    PeriodTo = end
};

IReadOnlyList<ConsumptionReading> res = await octopus.Electricity.Consumption.GetAll(
    mpan, serial, req);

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
