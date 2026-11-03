namespace Mjcheetham.OctopusEnergy;

public interface IElectricityClient
{
    IConsumptionClient Consumption { get; }
}
