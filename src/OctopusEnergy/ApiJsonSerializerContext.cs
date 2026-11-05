using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

[JsonSourceGenerationOptions(
    GenerationMode = JsonSourceGenerationMode.Metadata,
    PropertyNameCaseInsensitive = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    RespectNullableAnnotations = true,
    Converters = [typeof(ApiDateTimeOffsetConverter)])]
[JsonSerializable(typeof(ApiPage<ConsumptionReading>))]
[JsonSerializable(typeof(Account))]
internal partial class ApiJsonSerializerContext : JsonSerializerContext
{
}
