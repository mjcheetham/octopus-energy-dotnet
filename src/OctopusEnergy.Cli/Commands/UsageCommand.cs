using System.CommandLine;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class UsageCommand : Command
{
    public UsageCommand(Func<IConnection> getConnection, IStdio stdio)
        : base("usage", "Read electricity or gas consumption.")
    {
        Add(new ConsumptionCommand(FuelType.Electricity, getConnection, stdio));
        Add(new ConsumptionCommand(FuelType.Gas, getConnection, stdio));
    }
}
