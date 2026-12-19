namespace xOpti.Domain.Values;

/// <summary>
/// Meanings of the legacy <c>tx_header.status</c> column by transaction
/// family. The column is a single character, so the codes are kept as
/// strings; <see cref="Describe"/> renders the label used by screens and
/// printed documents.
/// </summary>
public static class TxStatus
{
    public const string Draft = "0";
    public const string Posted = "1";

    public const string SalesOrderDraft = "0";
    public const string SalesOrderConfirmed = "1";
    public const string SalesOrderCancelled = "2";
    public const string SalesOrderInvoiced = "3";

    public const string InvoiceNormal = "0";
    public const string InvoiceRefunded = "-1";

    public static string Describe(string txType, string? status) => txType switch
    {
        "SA" => status switch
        {
            SalesOrderDraft => "Draft",
            SalesOrderConfirmed => "Confirmed",
            SalesOrderCancelled => "Cancelled",
            SalesOrderInvoiced => "Invoiced",
            _ => status ?? string.Empty,
        },
        "RC" => status switch
        {
            InvoiceNormal => "Normal",
            InvoiceRefunded => "Refunded",
            _ => status ?? string.Empty,
        },
        // Legacy stock receipts and rejections predate the draft/post
        // split and carry no status; they were posted when saved.
        "SR" or "RJ" or "SJ" => status switch
        {
            Draft => "Draft",
            Posted => "Posted",
            null => "Posted",
            _ => status,
        },
        _ => status switch
        {
            Draft => "Draft",
            Posted => "Posted",
            _ => status ?? string.Empty,
        },
    };
}
