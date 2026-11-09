using System.CommandLine;
using Mjcheetham.OctopusEnergy.Cli.Options;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class ProductViewCommand : ProductOutputCommand
{
    private readonly Argument<string> _productCode = new("product-code")
    {
        Description = "Product code returned by product list."
    };

    public ProductViewCommand(Func<IConnection> getConnection, IStdio stdio)
        : base(getConnection, stdio, "view", "View metadata for a known product.")
    {
        Add(_productCode);
    }

    protected override async Task<int> ExecuteAsync(ParseResult pr, OutputFormat outputFormat, CancellationToken ct)
    {
        Product product = await CreateClient().Products.Get(pr.GetValue(_productCode)!, ct);

        switch (outputFormat)
        {
            case OutputFormat.Json:
                await WriteJsonAsync(product, CliJsonSerializerContext.Default.Product);
                return 0;
            case OutputFormat.Table:
                await WriteTableAsync(pr, [product]);
                return 0;
            case OutputFormat.Tsv:
                await WriteTsvAsync(pr, [product]);
                return 0;
        }

        return 0;
    }
}
