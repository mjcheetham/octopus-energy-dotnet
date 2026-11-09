using System.CommandLine;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class ProductCommand : Command
{
    public ProductCommand(Func<IConnection> getConnection, IStdio stdio)
        : base("product", "Discover products and inspect their metadata.")
    {
        Add(new ProductListCommand(getConnection, stdio));
        Add(new ProductViewCommand(getConnection, stdio));
        Add(new ProductTariffsCommand(getConnection, stdio));
    }
}
