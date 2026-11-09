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
[JsonSerializable(typeof(ElectricityMeterPointDetails))]
[JsonSerializable(typeof(Product))]
[JsonSerializable(typeof(ApiPage<Product>))]
[JsonSerializable(typeof(ProductTariffsResponse))]
[JsonSerializable(typeof(ApiPage<TariffRate>))]
internal partial class ApiJsonSerializerContext : JsonSerializerContext
{
}
