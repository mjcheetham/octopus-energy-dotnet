using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy.Cli;

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(IReadOnlyList<ConsumptionReading>), TypeInfoPropertyName = "ConsumptionReadings")]
internal partial class CliJsonSerializerContext : JsonSerializerContext
{
}
