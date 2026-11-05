using System.CommandLine;
using System.Globalization;
using System.Text.Json;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class ConsumptionCommand : Command
{
    private readonly FuelType _fuel;
    private readonly Func<IConnection> _getConnection;
    private readonly Argument<string> _meterPoint;
    private readonly Option<string> _grouping;
    private readonly Option<string> _serial = new("--serial", "-s")
    {
        Description = "Meter serial number.",
        Required = true
    };
    private readonly Option<string> _from = new("--from")
    {
        Description = "Inclusive start: ISO 8601 datetime or a date (UTC)."
    };
    private readonly Option<string> _to = new("--to")
    {
        Description = "Exclusive end; requires --from."
    };
    private readonly Option<int?> _limit = new("--limit", "-L")
    {
        Description = "Maximum readings to fetch (default: 100)."
    };
    private readonly Option<bool> _all = new("--all")
    {
        Description = "Fetch all matching readings instead of limiting results."
    };
    private readonly Option<bool> _oldestFirst = new("--oldest-first")
    {
        Description = "Return oldest readings first."
    };
    private readonly OutputOption _output = new();

    public ConsumptionCommand(FuelType fuel, Func<IConnection> getConnection)
        : base(GetCommandName(fuel), $"Read {GetCommandName(fuel)} consumption.")
    {
        _fuel = fuel;
        _getConnection = getConnection;

        var meterPointName = fuel == FuelType.Electricity ? "mpan" : "mprn";
        _meterPoint = new(meterPointName)
        {
            Description = $"The meter point's {meterPointName.ToUpperInvariant()}."
        };

        _grouping = new("--group-by")
        {
            Description = fuel == FuelType.Electricity
                ? "Group by half-hourly, hour, day, week, month, or quarter."
                : "Aggregate by hour, day, week, month, or quarter."
        };

        Add(_meterPoint);
        Add(_serial);
        Add(_from);
        Add(_to);
        Add(_grouping);
        Add(_limit);
        Add(_all);
        Add(_oldestFirst);
        Add(_output);
        SetAction(ExecuteAsync);
    }

    private async Task<int> ExecuteAsync(ParseResult pr, CancellationToken ct)
    {
        var output = pr.InvocationConfiguration.Output;
        int? requestedLimit = pr.GetValue(_limit);
        bool fetchAll = pr.GetValue(_all);

        if (requestedLimit is <= 0 || (fetchAll && requestedLimit.HasValue))
        {
            throw new ArgumentException("--limit must be positive and cannot be combined with --all.");
        }

        int maximum = requestedLimit ?? 100;
        var request = new ConsumptionRequest
        {
            PeriodFrom = ParseDate(pr.GetValue(_from), "--from"),
            PeriodTo = ParseDate(pr.GetValue(_to), "--to"),
            GroupBy = ParseGrouping(pr.GetValue(_grouping)),
            OrderBy = pr.GetValue(_oldestFirst) ? ConsumptionOrder.OldestFirst : null,
            PageSize = fetchAll ? 1_000 : Math.Min(maximum, 25_000)
        };

        if (request.PeriodTo is { } periodTo
            && (request.PeriodFrom is null || periodTo < request.PeriodFrom.Value))
        {
            throw new ArgumentException("--to requires --from and cannot precede it.");
        }

        var client = new OctopusClient(_getConnection());
        var consumption = _fuel == FuelType.Electricity
            ? client.Electricity.Consumption
            : client.Gas.Consumption;

        string point = pr.GetValue(_meterPoint)!;
        string meterSerial = pr.GetValue(_serial)!;
        IReadOnlyList<ConsumptionReading> readings;

        if (fetchAll)
        {
            readings = await consumption.GetAll(point, meterSerial, request, ct);
        }
        else
        {
            var results = new List<ConsumptionReading>();
            var pageNumber = 1;

            while (results.Count < maximum)
            {
                ct.ThrowIfCancellationRequested();
                ApiPage<ConsumptionReading> page = await consumption.GetPage(
                    point, meterSerial, request, pageNumber++, ct);
                results.AddRange(page.Results.Take(maximum - results.Count));

                if (page.Next is null || page.Results.Count == 0)
                {
                    break;
                }
            }

            readings = results;
        }

        OutputFormat outputFormat = pr.GetValue(_output);

        if (outputFormat == OutputFormat.Json)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(
                readings, CliJsonSerializerContext.Default.ConsumptionReadings));
            return 0;
        }

        if (outputFormat == OutputFormat.Table)
        {
            string unit = _fuel == FuelType.Electricity ? "kWh" : "API units";
            await output.WriteLineAsync($"START\tEND\tCONSUMPTION ({unit})");
        }

        foreach (ConsumptionReading reading in readings)
        {
            await output.WriteLineAsync(
                $"{reading.IntervalStart.ToString("O", CultureInfo.InvariantCulture)}\t" +
                $"{reading.IntervalEnd.ToString("O", CultureInfo.InvariantCulture)}\t" +
                reading.Consumption.ToString(CultureInfo.InvariantCulture));
        }

        return 0;
    }

    private static string GetCommandName(FuelType fuel)
    {
        return fuel switch
        {
            FuelType.Electricity => "electricity",
            FuelType.Gas => "gas",
            _ => throw new ArgumentOutOfRangeException(nameof(fuel))
        };
    }

    private static DateTimeOffset? ParseDate(string? value, string option)
    {
        if (value is null)
        {
            return null;
        }

        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date))
        {
            return date;
        }

        throw new ArgumentException($"{option} must be a date or ISO 8601 datetime.");
    }

    private static ConsumptionGrouping? ParseGrouping(string? value)
    {
        return value?.ToLowerInvariant() switch
        {
            null => null,
            "half-hourly" => ConsumptionGrouping.HalfHourly,
            "hour" => ConsumptionGrouping.Hour,
            "day" => ConsumptionGrouping.Day,
            "week" => ConsumptionGrouping.Week,
            "month" => ConsumptionGrouping.Month,
            "quarter" => ConsumptionGrouping.Quarter,
            _ => throw new ArgumentException(
                "--group-by must be half-hourly (electricity only), hour, day, week, month, or quarter.")
        };
    }
}
