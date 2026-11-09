using System.CommandLine;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class TariffCommand : Command
{
    public TariffCommand(Func<IConnection> getConnection, IStdio stdio)
        : base("tariff", "Read tariff unit-rate and standing-charge histories.")
    {
        Add(new TariffPricingCommand(FuelType.Electricity, getConnection, stdio));
        Add(new TariffPricingCommand(FuelType.Gas, getConnection, stdio));
    }
}
