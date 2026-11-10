using System.CommandLine;
using System.Globalization;
using Mjcheetham.OctopusEnergy.Cli.Options;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class TariffPricingCommand : OctopusCommand<TariffPricingCommand.TariffPriceRow>
{
    private readonly FuelType _fuel;
    private readonly Argument<string> _tariffCode;
    private readonly Option<string> _product = new("--product")
    {
        Description = "Explicit product code; required when it cannot be inferred from the tariff code.",
        HelpName = "product-code"
    };
    private readonly Option<string> _type;
    private readonly Option<string> _from = new("--from")
    {
        Description = "Inclusive start: ISO 8601 datetime or date (UTC)."
    };
    private readonly Option<string> _to = new("--to")
    {
        Description = "Exclusive end; requires --from."
    };
    private readonly Option<int?> _limit = new("--limit", "-L")
    {
        Description = "Maximum price records to fetch (default: 100)."
    };
    private readonly Option<bool> _all = new("--all")
    {
        Description = "Fetch all matching price records instead of limiting results."
    };

    public TariffPricingCommand(FuelType fuel, Func<IConnection> getConnection, IStdio stdio)
        : base(getConnection, stdio, GetCommandName(fuel), $"Read {GetCommandName(fuel)} tariff prices.")
    {
        _fuel = fuel;
        if (fuel == FuelType.Electricity)
        {
            Aliases.Add("elec");
        }

        _tariffCode = new("tariff-code")
        {
            Description = fuel == FuelType.Electricity
                ? "Electricity tariff code."
                : "Gas tariff code."
        };

        string[] validTypes = fuel == FuelType.Electricity
            ? ["standard", "day", "night", "ev-device-peak", "ev-device-off-peak", "standing"]
            : ["standard", "standing"];

        _type = new("--type")
        {
            Description = "Price type: unit rates are p/kWh; standing charges are p/day." +
                          Environment.NewLine +
                          "Types: " + string.Join(", ", validTypes),
            DefaultValueFactory = _ => "standard",
            HelpName = "type"
        };
        _type.AcceptOnlyFromAmong(validTypes);

        Add(_tariffCode);
        Add(_product);
        Add(_type);
        Add(_from);
        Add(_to);
        Add(_limit);
        Add(_all);

        AddOutputField("valid_from", "FROM",
            row => row.Rate.ValidFrom?.ToString("O", CultureInfo.InvariantCulture));
        AddOutputField("valid_to", "TO",
            row => row.Rate.ValidTo?.ToString("O", CultureInfo.InvariantCulture));
        AddOutputField("value_exc_vat", "EX VAT",
            row => row.Rate.ValueExcVat.ToString(CultureInfo.InvariantCulture));
        AddOutputField("value_inc_vat", "INC VAT",
            row => row.Rate.ValueIncVat.ToString(CultureInfo.InvariantCulture));
        AddOutputField("unit", "UNIT", row => row.Unit);
        AddOutputField("payment_method", "PAYMENT METHOD", row => row.Rate.PaymentMethod, false);
    }

    protected override async Task<int> ExecuteAsync(ParseResult pr, OutputFormat outputFormat, CancellationToken ct)
    {
        int? requestedLimit = pr.GetValue(_limit);
        bool fetchAll = pr.GetValue(_all);
        if (requestedLimit is <= 0 || (fetchAll && requestedLimit.HasValue))
        {
            throw new ArgumentException("--limit must be positive and cannot be combined with --all.");
        }

        int maximum = requestedLimit ?? 100;
        var request = new TariffRateRequest
        {
            PeriodFrom = ParseDate(pr.GetValue(_from), "--from"),
            PeriodTo = ParseDate(pr.GetValue(_to), "--to"),
            PageSize = fetchAll ? 1_500 : Math.Min(maximum, 1_500)
        };
        if (request.PeriodTo is { } periodTo
            && (request.PeriodFrom is null || periodTo < request.PeriodFrom.Value))
        {
            throw new ArgumentException("--to requires --from and cannot precede it.");
        }

        string tariffCode = pr.GetValue(_tariffCode)!;
        ArgumentException.ThrowIfNullOrWhiteSpace(tariffCode);
        string? productCode = pr.GetValue(_product);
        if (productCode is null && !TariffCodeParser.TryGetProductCode(tariffCode, out productCode))
        {
            throw new ArgumentException("Cannot infer the product code from this tariff code; specify --product.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(productCode);
        string type = pr.GetValue(_type)!;
        ITariffRatesClient client = GetRatesClient(CreateClient(), type);
        IReadOnlyList<TariffRate> rates;

        if (fetchAll)
        {
            rates = await client.GetAll(productCode, tariffCode, request, ct);
        }
        else
        {
            var results = new List<TariffRate>();
            var pageNumber = 1;
            while (results.Count < maximum)
            {
                ct.ThrowIfCancellationRequested();
                ApiPage<TariffRate> page = await client.GetPage(productCode, tariffCode, request, pageNumber++, ct);
                results.AddRange(page.Results.Take(maximum - results.Count));
                if (page.Next is null || page.Results.Count == 0)
                {
                    break;
                }
            }

            rates = results;
        }

        string unit = type == "standing" ? "p/day" : "p/kWh";
        IEnumerable<TariffPriceRow> rows = rates.Select(rate => new TariffPriceRow(rate, unit));
        switch (outputFormat)
        {
            case OutputFormat.Json:
                await WriteJsonAsync(rates, CliJsonSerializerContext.Default.TariffRates);
                return 0;
            case OutputFormat.Table:
                await WriteTableAsync(pr, rows);
                return 0;
            case OutputFormat.Tsv:
                await WriteTsvAsync(pr, rows);
                return 0;
        }

        return 0;
    }

    private ITariffRatesClient GetRatesClient(IOctopusClient client, string type)
    {
        if (_fuel == FuelType.Gas)
        {
            return type switch
            {
                "standard" => client.Gas.Tariffs.StandardUnitRates,
                "standing" => client.Gas.Tariffs.StandingCharges,
                _ => throw new ArgumentException("The selected price type is not supported for gas.")
            };
        }

        return type switch
        {
            "standard" => client.Electricity.Tariffs.StandardUnitRates,
            "day" => client.Electricity.Tariffs.DayUnitRates,
            "night" => client.Electricity.Tariffs.NightUnitRates,
            "ev-device-peak" => client.Electricity.Tariffs.EvDevicePeakUnitRates,
            "ev-device-off-peak" => client.Electricity.Tariffs.EvDeviceOffPeakUnitRates,
            "standing" => client.Electricity.Tariffs.StandingCharges,
            _ => throw new ArgumentException("The selected electricity price type is not supported.")
        };
    }

    private static string GetCommandName(FuelType fuel) => fuel switch
    {
        FuelType.Electricity => "electricity",
        FuelType.Gas => "gas",
        _ => throw new ArgumentOutOfRangeException(nameof(fuel))
    };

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

    internal sealed record TariffPriceRow(TariffRate Rate, string Unit);
}
