using xOpti.Application.Reporting;

namespace xOpti.Application.Tests.Reporting;

public static class StockReceivedNormalizationTests
{
    [Theory]
    [InlineData("114996", "SR00114996")]
    [InlineData("14996", "SR00014996")]
    [InlineData("SR114996", "SR114996")]
    [InlineData("sr00114996", "SR00114996")]
    [InlineData("SR00114996", "SR00114996")]
    [InlineData("00043878", "SR00043878")]
    [InlineData("99999999", "SR99999999")]
    public static void Normalize_PadsNumericInput(string input, string expected) =>
        Assert.Equal(expected, PrintStockReceivedCommand.Normalize(input));

    [Fact]
    public static void Normalize_LeavesNonNumericInputPrefixed() =>
        Assert.Equal("SR114996A", PrintStockReceivedCommand.Normalize("114996A"));
}
