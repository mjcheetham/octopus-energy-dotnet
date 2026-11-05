namespace Mjcheetham.OctopusEnergy;

public sealed class AccountsClient : IAccountsClient
{
    private readonly IConnection _connection;

    public AccountsClient(IConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        _connection = connection;
    }

    public Task<Account> Get(string accountNumber, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountNumber);
        ct.ThrowIfCancellationRequested();

        if (accountNumber is "." or "..")
        {
            throw new ArgumentException(
                "An account number cannot be a relative path segment.", nameof(accountNumber));
        }

        accountNumber = accountNumber.ToUpperInvariant();

        return _connection.Get<Account>(
            new Uri($"accounts/{Uri.EscapeDataString(accountNumber)}/", UriKind.Relative), ct);
    }
}
