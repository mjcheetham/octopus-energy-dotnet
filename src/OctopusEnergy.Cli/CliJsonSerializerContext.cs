using System.Text.Json.Serialization;
using Mjcheetham.OctopusEnergy.Cli.Commands;

namespace Mjcheetham.OctopusEnergy.Cli;

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(IReadOnlyList<ConsumptionReading>), TypeInfoPropertyName = "ConsumptionReadings")]
[JsonSerializable(typeof(IReadOnlyList<Product>), TypeInfoPropertyName = "Products")]
[JsonSerializable(typeof(Product))]
[JsonSerializable(typeof(IReadOnlyList<ProductTariff>), TypeInfoPropertyName = "ProductTariffs")]
[JsonSerializable(typeof(IReadOnlyList<TariffRate>), TypeInfoPropertyName = "TariffRates")]
[JsonSerializable(typeof(Account))]
[JsonSerializable(typeof(IReadOnlyList<AccountAgreementsCommand.AccountAgreementRow>), TypeInfoPropertyName = "AccountAgreements")]
[JsonSerializable(typeof(ElectricityMeterPointDetails))]
internal partial class CliJsonSerializerContext : JsonSerializerContext;
