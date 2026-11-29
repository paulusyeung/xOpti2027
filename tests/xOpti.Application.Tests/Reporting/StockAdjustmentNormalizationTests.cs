using xOpti.Application.Reporting;

namespace xOpti.Application.Tests.Reporting;

public static class StockAdjustmentNormalizationTests
{
    [Theory]
    [InlineData("3163", "SJ00003163")]
    [InlineData("13163", "SJ00013163")]
    [InlineData("SJ3163", "SJ00003163")]
    [InlineData("sj00003136", "SJ00003136")]
    [InlineData("00003136", "SJ00003136")]
    [InlineData("99999999", "SJ99999999")]
    public static void Normalize_PadsNumericInput(string input, string expected) =>
        Assert.Equal(expected, PrintStockAdjustmentCommand.Normalize(input));

    [Fact]
    public static void Normalize_LeavesNonNumericInputPrefixed() =>
        Assert.Equal("SJ3163A", PrintStockAdjustmentCommand.Normalize("3163A"));
}
