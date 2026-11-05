using System.CommandLine;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class MeterPointCommand : Command
{
    public MeterPointCommand(Func<IConnection> getConnection)
        : base("meter-point", "Look up meter-point metadata.")
    {
        Add(new MeterPointViewCommand(getConnection));
    }
}
