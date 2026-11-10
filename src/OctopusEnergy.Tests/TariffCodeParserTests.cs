namespace Mjcheetham.OctopusEnergy.Tests;

public sealed class TariffCodeParserTests
{
    [Theory]
    [InlineData("E-1R-AGILE-24-10-01-A", "AGILE-24-10-01")]
    [InlineData("E-2R-VAR-22-11-01-N", "VAR-22-11-01")]
    [InlineData("E-4R-INTELLI-VAR-26-01-01-P", "INTELLI-VAR-26-01-01")]
    [InlineData("G-1R-VAR-22-11-01-A", "VAR-22-11-01")]
    [InlineData("E-1R-MiXeD_26--01-01-B", "MiXeD_26--01-01")]
    [InlineData("E-12R-A-A", "A")]
    public void ExtractsTheCompleteProductSegment(string tariffCode, string expected)
    {
        Assert.True(TariffCodeParser.TryGetProductCode(tariffCode, out var productCode));
        Assert.Equal(expected, productCode);

        var agreement = new TariffAgreement { TariffCode = tariffCode, ValidFrom = DateTimeOffset.UnixEpoch };
        Assert.Equal(expected, agreement.ProductCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("AGILE-24-10-01")]
    [InlineData("X-1R-PRODUCT-A")]
    [InlineData("E-0R-PRODUCT-A")]
    [InlineData("E-R-PRODUCT-A")]
    [InlineData("E-1-PRODUCT-A")]
    [InlineData("E-1R--A")]
    [InlineData("E-1R-PRODUCT-AA")]
    [InlineData("E-1R-PRODUCT-_A")]
    [InlineData("E-1R-../-A")]
    [InlineData("E-1R-PRODUCT-A\n")]
    [InlineData(" E-1R-PRODUCT-A")]
    public void DoesNotGuessForUnrecognisedFormats(string? tariffCode)
    {
        Assert.False(TariffCodeParser.TryGetProductCode(tariffCode, out var productCode));
        Assert.Null(productCode);
    }
}
