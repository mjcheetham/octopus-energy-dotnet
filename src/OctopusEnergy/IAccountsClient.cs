namespace Mjcheetham.OctopusEnergy;

public interface IAccountsClient
{
    /// <summary>Fetches a known account, including its properties, meter points, and meters.</summary>
    /// <param name="accountNumber">The account number, in any case, shown on a bill or in the account dashboard.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<Account> Get(string accountNumber, CancellationToken ct = default);
}
