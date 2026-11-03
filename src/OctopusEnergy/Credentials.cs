namespace Mjcheetham.OctopusEnergy;

public sealed class Credentials
{
    public Credentials(string apiKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        if (apiKey.Contains(':'))
        {
            throw new ArgumentException("An API key cannot contain a colon.", nameof(apiKey));
        }

        ApiKey = apiKey;
    }

    public string ApiKey { get; }
}
