using System.CommandLine;

namespace Mjcheetham.OctopusEnergy.Cli.Commands;

internal sealed class AccountCommand : Command
{
    public AccountCommand(Func<IConnection> getConnection, IStdio stdio)
        : base("account", "Inspect account properties, meters, and tariff agreements.")
    {
        Add(new AccountViewCommand(getConnection, stdio));
        Add(new AccountAgreementsCommand(getConnection, stdio));
    }
}
