using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record WholesalesSummaryByNoRowDto(
    string RowKind,
    string SortOrder,
    string Date,
    string WholesalesNumber,
    string StaffCode,
    string ReferenceNumber,
    string Particulars,
    IReadOnlyList<string> Skus,
    decimal SalesAmount,
    decimal TotalTax,
    decimal Freight,
    decimal TotalAmount);

public sealed record WholesalesSummaryByNoDto(
    string TxNumberFrom,
    string TxNumberTo,
    IReadOnlyList<WholesalesSummaryByNoRowDto> Rows,
    decimal TotalSalesAmount,
    decimal TotalTax,
    decimal TotalFreight,
    decimal TotalAmount,
    int InvoiceCount,
    int RefundCount,
    decimal AverageGrossSalesPerInvoice);

public interface IWholesalesSummaryByNoStore
{
    Task<WholesalesSummaryByNoDto> QueryAsync(
        string txNumberFrom, string txNumberTo, CancellationToken cancellationToken);
}

public sealed record GetWholesalesSummaryByNoQuery(string TxNumberFrom, string TxNumberTo)
    : IQuery<WholesalesSummaryByNoDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetWholesalesSummaryByNoHandler(IWholesalesSummaryByNoStore store)
    : IRequestHandler<GetWholesalesSummaryByNoQuery, WholesalesSummaryByNoDto>
{
    public Task<WholesalesSummaryByNoDto> Handle(
        GetWholesalesSummaryByNoQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.TxNumberFrom, request.TxNumberTo, cancellationToken);
}

public sealed record ExportWholesalesSummaryByNoQuery(string TxNumberFrom, string TxNumberTo)
    : IQuery<WholesalesSummaryExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Wholesales Summary (By No.).xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public interface IWholesalesSummaryByNoExportWriter
{
    byte[] Write(WholesalesSummaryByNoDto report);
}

public sealed class ExportWholesalesSummaryByNoHandler(
    IWholesalesSummaryByNoStore store,
    IWholesalesSummaryByNoExportWriter writer)
    : IRequestHandler<ExportWholesalesSummaryByNoQuery, WholesalesSummaryExportResult>
{
    public async Task<WholesalesSummaryExportResult> Handle(
        ExportWholesalesSummaryByNoQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(
            request.TxNumberFrom, request.TxNumberTo, cancellationToken);
        var content = writer.Write(report);
        return new WholesalesSummaryExportResult(
            ExportWholesalesSummaryByNoQuery.FileName,
            ExportWholesalesSummaryByNoQuery.ContentType,
            content);
    }
}

/// <summary>The sample report range used when the page is first opened or reset.</summary>
public static class WholesalesSummaryByNoDefaults
{
    public static string From => "WC00000790";
    public static string To => "WR00000791";
}
