using System.CommandLine;
using System.Globalization;
using Mjcheetham.OctopusEnergy.Cli.Options;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class ProductListCommand : ProductOutputCommand
{
    private readonly Option<bool?> _variable = CreateBooleanFilter("--variable", "Filter variable products");
    private readonly Option<bool?> _green = CreateBooleanFilter("--green", "Filter green products");
    private readonly Option<bool?> _tracker = CreateBooleanFilter("--tracker", "Filter tracker products");
    private readonly Option<bool?> _prepay = CreateBooleanFilter("--prepay", "Filter pre-pay products");
    private readonly Option<bool?> _business = CreateBooleanFilter("--business", "Filter business products");
    private readonly Option<string> _brand = new("--brand")
    {
        Description = "Filter by brand."
    };
    private readonly Option<string> _availableAt = new("--available-at")
    {
        Description = "Products available at an ISO 8601 datetime or date (UTC); defaults to now."
    };
    private readonly Option<int?> _limit = new("--limit", "-L")
    {
        Description = "Maximum products to fetch (default: 100)."
    };
    private readonly Option<bool> _all = new("--all")
    {
        Description = "Fetch all matching products instead of limiting results."
    };

    public ProductListCommand(Func<IConnection> getConnection, IStdio stdio)
        : base(getConnection, stdio, "list", "List products available for new agreements.")
    {
        Add(_variable);
        Add(_green);
        Add(_tracker);
        Add(_prepay);
        Add(_business);
        Add(_brand);
        Add(_availableAt);
        Add(_limit);
        Add(_all);
    }

    protected override async Task<int> ExecuteAsync(ParseResult pr, OutputFormat outputFormat, CancellationToken ct)
    {
        int? requestedLimit = pr.GetValue(_limit);
        bool fetchAll = pr.GetValue(_all);

        if (requestedLimit is <= 0 || (fetchAll && requestedLimit.HasValue))
        {
            throw new ArgumentException("--limit must be positive and cannot be combined with --all.");
        }

        string? brand = pr.GetValue(_brand);
        if (brand is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(brand);
        }

        var request = new ProductRequest
        {
            IsVariable = pr.GetValue(_variable),
            IsGreen = pr.GetValue(_green),
            IsTracker = pr.GetValue(_tracker),
            IsPrepay = pr.GetValue(_prepay),
            IsBusiness = pr.GetValue(_business),
            Brand = brand,
            AvailableAt = ParseAvailableAt(pr.GetValue(_availableAt))
        };
        IProductsClient client = CreateClient().Products;
        IReadOnlyList<Product> products;

        if (fetchAll)
        {
            products = await client.GetAll(request, ct);
        }
        else
        {
            int maximum = requestedLimit ?? 100;
            var results = new List<Product>();
            var pageNumber = 1;

            while (results.Count < maximum)
            {
                ct.ThrowIfCancellationRequested();
                ApiPage<Product> page = await client.GetPage(request, pageNumber++, ct);
                results.AddRange(page.Results.Take(maximum - results.Count));

                if (page.Next is null || page.Results.Count == 0)
                {
                    break;
                }
            }

            products = results;
        }

        switch (outputFormat)
        {
            case OutputFormat.Json:
                await WriteJsonAsync(products, CliJsonSerializerContext.Default.Products);
                return 0;
            case OutputFormat.Table:
                await WriteTableAsync(pr, products);
                return 0;
            case OutputFormat.Tsv:
                await WriteTsvAsync(pr, products);
                return 0;
        }

        return 0;
    }

    private static Option<bool?> CreateBooleanFilter(string name, string description) => new(name)
    {
        Description = description + "; requires true or false.",
        HelpName = "true|false",
        Arity = ArgumentArity.ExactlyOne
    };

    private static DateTimeOffset? ParseAvailableAt(string? value)
    {
        if (value is null)
        {
            return null;
        }

        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date))
        {
            return date;
        }

        throw new ArgumentException("--available-at must be a date or ISO 8601 datetime.");
    }
}
