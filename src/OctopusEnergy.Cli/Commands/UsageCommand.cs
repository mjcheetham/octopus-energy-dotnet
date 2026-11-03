using System.CommandLine;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class UsageCommand : Command
{
    public UsageCommand(Func<IConnection> getConnection)
        : base("usage", "Read electricity or gas consumption.")
    {
        Add(new ConsumptionCommand(FuelType.Electricity, getConnection));
        Add(new ConsumptionCommand(FuelType.Gas, getConnection));
    }
}
