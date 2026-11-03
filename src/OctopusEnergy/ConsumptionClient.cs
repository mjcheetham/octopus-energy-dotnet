using System.Globalization;

namespace Mjcheetham.OctopusEnergy;

internal sealed class ConsumptionClient(
    IConnection connection, string meterPointPath, bool supportsHalfHourly) : IConsumptionClient
{
    public async Task<IReadOnlyList<ConsumptionReading>> GetAll(
        string meterPoint,
        string serialNumber,
        ConsumptionRequest? request = null,
        CancellationToken ct = default)
    {
        var endpoint = CreateEndpoint(meterPoint, serialNumber, request, 1);
        var uri = new Uri(connection.BaseAddress, endpoint);
        var visitedPages = new HashSet<Uri>();
        var readings = new List<ConsumptionReading>();

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            if (!visitedPages.Add(uri))
            {
                throw new InvalidOperationException("The API returned a repeated pagination link.");
            }

            var page = await connection.Get<ApiPage<ConsumptionReading>>(uri, ct)
                .ConfigureAwait(false);
            readings.AddRange(page.Results);

            if (page.Next is null)
            {
                return readings.AsReadOnly();
            }

            uri = new Uri(uri, page.Next);
        }
    }

    public Task<ApiPage<ConsumptionReading>> GetPage(
        string meterPoint,
        string serialNumber,
        ConsumptionRequest? request = null,
        int page = 1,
        CancellationToken ct = default)
    {
        return connection.Get<ApiPage<ConsumptionReading>>(
            CreateEndpoint(meterPoint, serialNumber, request, page), ct);
    }

    private Uri CreateEndpoint(string meterPoint, string serialNumber, ConsumptionRequest? request, int page)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(meterPoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(serialNumber);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        if (meterPoint is "." or "..")
        {
            throw new ArgumentException("A meter point cannot be a relative path segment.", nameof(meterPoint));
        }

        if (serialNumber is "." or "..")
        {
            throw new ArgumentException("A serial number cannot be a relative path segment.", nameof(serialNumber));
        }

        var parameters = new List<KeyValuePair<string, string>>();

        if (request?.PeriodFrom is { } periodFrom)
        {
            parameters.Add(new("period_from", periodFrom.ToString("O", CultureInfo.InvariantCulture)));
        }

        if (request?.PeriodTo is { } periodTo)
        {
            if (request.PeriodFrom is null || periodTo < request.PeriodFrom.Value)
            {
                throw new ArgumentException(
                    $"{nameof(ConsumptionRequest.PeriodTo)} requires {nameof(ConsumptionRequest.PeriodFrom)} and cannot precede it.",
                    nameof(request));
            }

            parameters.Add(new("period_to", periodTo.ToString("O", CultureInfo.InvariantCulture)));
        }

        if (request?.PageSize is { } pageSize)
        {
            if (pageSize is < 1 or > 25_000)
            {
                throw new ArgumentOutOfRangeException(nameof(request),
                    $"{nameof(ConsumptionRequest.PageSize)} must be between 1 and 25,000.");
            }

            parameters.Add(new("page_size", pageSize.ToString(CultureInfo.InvariantCulture)));
        }

        if (request?.OrderBy is { } orderBy)
        {
            var value = orderBy switch
            {
                ConsumptionOrder.OldestFirst => "period",
                ConsumptionOrder.NewestFirst => "-period",
                _ => throw new ArgumentOutOfRangeException(nameof(request), "The consumption ordering is not supported.")
            };
            parameters.Add(new("order_by", value));
        }

        if (request?.GroupBy is { } groupBy)
        {
            var value = groupBy switch
            {
                ConsumptionGrouping.HalfHourly when supportsHalfHourly => null,
                ConsumptionGrouping.HalfHourly => throw new ArgumentException(
                    $"{nameof(ConsumptionGrouping.HalfHourly)} grouping is only valid for electricity consumption.", nameof(request)),
                ConsumptionGrouping.Hour => "hour",
                ConsumptionGrouping.Day => "day",
                ConsumptionGrouping.Week => "week",
                ConsumptionGrouping.Month => "month",
                ConsumptionGrouping.Quarter => "quarter",
                _ => throw new ArgumentOutOfRangeException(nameof(request), "The consumption grouping is not supported.")
            };

            if (value is not null)
            {
                parameters.Add(new("group_by", value));
            }
        }

        if (page != 1)
        {
            parameters.Add(new("page", page.ToString(CultureInfo.InvariantCulture)));
        }

        var path = $"{meterPointPath}/{Uri.EscapeDataString(meterPoint)}/meters/{Uri.EscapeDataString(serialNumber)}/consumption/";
        var query = string.Join("&", parameters.Select(parameter => $"{parameter.Key}={Uri.EscapeDataString(parameter.Value)}"));

        return new Uri(query.Length == 0 ? path : $"{path}?{query}", UriKind.Relative);
    }
}
