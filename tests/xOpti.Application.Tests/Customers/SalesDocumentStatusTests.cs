using xOpti.Application.Customers;

namespace xOpti.Application.Tests.Customers;

public static class SalesDocumentStatusTests
{
    [Theory]
    [InlineData("SA", "0", "Draft")]
    [InlineData("SA", "1", "Confirmed")]
    [InlineData("SA", "2", "Cancelled")]
    [InlineData("SA", "3", "Invoiced")]
    [InlineData("RC", "0", "Normal")]
    [InlineData("RC", "-1", "Refunded")]
    [InlineData("WC", "0", "Normal")]
    public static void Describe_UsesLegacyStatuses(string txType, string status, string expected) =>
        Assert.Equal(expected, SalesDocumentStatus.Describe(txType, status));

    [Fact]
    public static void Describe_PreservesUnknownValues() =>
        Assert.Equal("9", SalesDocumentStatus.Describe("SA", "9"));
}
