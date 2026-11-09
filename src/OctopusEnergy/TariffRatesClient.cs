using System.Globalization;

namespace Mjcheetham.OctopusEnergy;

internal sealed class TariffRatesClient(
    IConnection connection, string tariffPath, string pricePath) : ITariffRatesClient
{
    public async Task<IReadOnlyList<TariffRate>> GetAll(
        string productCode,
        string tariffCode,
        TariffRateRequest? request = null,
        CancellationToken ct = default)
    {
        var endpoint = CreateEndpoint(productCode, tariffCode, request, 1);
        ct.ThrowIfCancellationRequested();

        var uri = new Uri(connection.BaseAddress, endpoint);
        var visitedPages = new HashSet<Uri>();
        var rates = new List<TariffRate>();

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            if (!visitedPages.Add(uri))
            {
                throw new InvalidOperationException("The API returned a repeated pagination link.");
            }

            var page = await connection.Get<ApiPage<TariffRate>>(uri, ct).ConfigureAwait(false);
            rates.AddRange(page.Results);

            if (page.Next is null)
            {
                return rates.AsReadOnly();
            }

            uri = new Uri(uri, page.Next);
        }
    }

    public Task<ApiPage<TariffRate>> GetPage(
        string productCode,
        string tariffCode,
        TariffRateRequest? request = null,
        int page = 1,
        CancellationToken ct = default)
    {
        var endpoint = CreateEndpoint(productCode, tariffCode, request, page);
        ct.ThrowIfCancellationRequested();

        return connection.Get<ApiPage<TariffRate>>(endpoint, ct);
    }

    private Uri CreateEndpoint(string productCode, string tariffCode, TariffRateRequest? request, int page)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(tariffCode);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        if (productCode is "." or "..")
        {
            throw new ArgumentException("A product code cannot be a relative path segment.", nameof(productCode));
        }

        if (tariffCode is "." or "..")
        {
            throw new ArgumentException("A tariff code cannot be a relative path segment.", nameof(tariffCode));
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
                    $"{nameof(TariffRateRequest.PeriodTo)} requires {nameof(TariffRateRequest.PeriodFrom)} and cannot precede it.",
                    nameof(request));
            }

            parameters.Add(new("period_to", periodTo.ToString("O", CultureInfo.InvariantCulture)));
        }

        if (request?.PageSize is { } pageSize)
        {
            if (pageSize is < 1 or > 1_500)
            {
                throw new ArgumentOutOfRangeException(nameof(request),
                    $"{nameof(TariffRateRequest.PageSize)} must be between 1 and 1,500.");
            }

            parameters.Add(new("page_size", pageSize.ToString(CultureInfo.InvariantCulture)));
        }

        if (page != 1)
        {
            parameters.Add(new("page", page.ToString(CultureInfo.InvariantCulture)));
        }

        var path = $"products/{Uri.EscapeDataString(productCode)}/{tariffPath}/{Uri.EscapeDataString(tariffCode)}/{pricePath}/";
        var query = string.Join("&", parameters.Select(parameter => $"{parameter.Key}={Uri.EscapeDataString(parameter.Value)}"));
        return new Uri(query.Length == 0 ? path : $"{path}?{query}", UriKind.Relative);
    }
}
