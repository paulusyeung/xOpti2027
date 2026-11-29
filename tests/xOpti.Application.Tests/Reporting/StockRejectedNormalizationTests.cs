using xOpti.Application.Reporting;

namespace xOpti.Application.Tests.Reporting;

public static class StockRejectedNormalizationTests
{
    [Theory]
    [InlineData("1549", "RJ00001549")]
    [InlineData("1910", "RJ00001910")]
    [InlineData("RJ1549", "RJ00001549")]
    [InlineData("rj00001549", "RJ00001549")]
    [InlineData("00001549", "RJ00001549")]
    [InlineData("99999999", "RJ99999999")]
    public static void Normalize_PadsNumericInput(string input, string expected) =>
        Assert.Equal(expected, PrintStockRejectedCommand.Normalize(input));

    [Fact]
    public static void Normalize_LeavesNonNumericInputPrefixed() =>
        Assert.Equal("RJ1549A", PrintStockRejectedCommand.Normalize("1549A"));
}
