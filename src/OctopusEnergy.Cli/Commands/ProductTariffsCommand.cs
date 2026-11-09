using System.CommandLine;
using Mjcheetham.OctopusEnergy.Cli.Options;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class ProductTariffsCommand : OctopusCommand<ProductTariff>
{
    private readonly Argument<string> _productCode = new("product-code")
    {
        Description = "Product code returned by product list."
    };
    private readonly Option<string> _fuel = new("--fuel")
    {
        Description = "Filter tariff options by fuel."
    };
    private readonly Option<string> _gsp = new("--gsp")
    {
        Description = "Filter by GSP group, such as _A or A."
    };

    public ProductTariffsCommand(Func<IConnection> getConnection, IStdio stdio)
        : base(getConnection, stdio, "tariffs", "List all regional tariff options for a product.")
    {
        _fuel.AcceptOnlyFromAmong("electricity", "gas");
        Add(_productCode);
        Add(_fuel);
        Add(_gsp);

        AddOutputField("code", "TARIFF", tariff => tariff.Code);
        AddOutputField("fuel", "FUEL", tariff => tariff.Fuel);
        AddOutputField("gsp_group", "GSP", tariff => tariff.GspGroup);
        AddOutputField("register_type", "REGISTER", tariff => tariff.RegisterType);
        AddOutputField("payment_method", "PAYMENT", tariff => tariff.PaymentMethod);
        AddOutputField("product_code", "PRODUCT", tariff => tariff.ProductCode, false);
    }

    protected override async Task<int> ExecuteAsync(ParseResult pr, OutputFormat outputFormat, CancellationToken ct)
    {
        string? fuel = pr.GetValue(_fuel);
        string? gsp = pr.GetValue(_gsp);
        if (gsp is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(gsp);
            gsp = gsp.Trim();
            if (!gsp.StartsWith('_'))
            {
                gsp = "_" + gsp;
            }
        }

        IReadOnlyList<ProductTariff> tariffs = await CreateClient().Products.GetTariffs(pr.GetValue(_productCode)!, ct);
        IReadOnlyList<ProductTariff> selected = tariffs.Where(tariff =>
                (fuel is null || tariff.Fuel == fuel)
                && (gsp is null || string.Equals(tariff.GspGroup, gsp, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        switch (outputFormat)
        {
            case OutputFormat.Json:
                await WriteJsonAsync(selected, CliJsonSerializerContext.Default.ProductTariffs);
                return 0;
            case OutputFormat.Table:
                await WriteTableAsync(pr, selected);
                return 0;
            case OutputFormat.Tsv:
                await WriteTsvAsync(pr, selected);
                return 0;
        }

        return 0;
    }
}
