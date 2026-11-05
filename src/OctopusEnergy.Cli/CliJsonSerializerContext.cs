using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy.Cli;

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(IReadOnlyList<ConsumptionReading>), TypeInfoPropertyName = "ConsumptionReadings")]
[JsonSerializable(typeof(Account))]
internal partial class CliJsonSerializerContext : JsonSerializerContext
{
}
