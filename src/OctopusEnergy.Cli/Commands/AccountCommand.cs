using System.CommandLine;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class AccountCommand : Command
{
    public AccountCommand(Func<IConnection> getConnection)
        : base("account", "Inspect account properties, meter points, and meters.")
    {
        Add(new AccountViewCommand(getConnection));
    }
}
