namespace Mjcheetham.OctopusEnergy;

public sealed class ElectricityMeterPointsClient : IElectricityMeterPointsClient
{
    private readonly IConnection _connection;

    public ElectricityMeterPointsClient(IConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        _connection = connection;
    }

    public Task<ElectricityMeterPointDetails> Get(string mpan, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mpan);
        ct.ThrowIfCancellationRequested();

        if (mpan is "." or "..")
        {
            throw new ArgumentException("An MPAN cannot be a relative path segment.", nameof(mpan));
        }

        return _connection.Get<ElectricityMeterPointDetails>(
            new Uri($"electricity-meter-points/{Uri.EscapeDataString(mpan)}/", UriKind.Relative), ct);
    }
}
