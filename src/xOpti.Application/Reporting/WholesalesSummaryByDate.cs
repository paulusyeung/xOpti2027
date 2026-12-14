using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record WholesalesSummaryRowDto(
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

public sealed record WholesalesSummaryByDateDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<WholesalesSummaryRowDto> Rows,
    decimal TotalSalesAmount,
    decimal TotalTax,
    decimal TotalFreight,
    decimal TotalAmount,
    int InvoiceCount,
    int RefundCount,
    decimal AverageGrossSalesPerInvoice);

public interface IWholesalesSummaryByDateStore
{
    Task<WholesalesSummaryByDateDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetWholesalesSummaryByDateQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<WholesalesSummaryByDateDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetWholesalesSummaryByDateHandler(IWholesalesSummaryByDateStore store)
    : IRequestHandler<GetWholesalesSummaryByDateQuery, WholesalesSummaryByDateDto>
{
    public Task<WholesalesSummaryByDateDto> Handle(
        GetWholesalesSummaryByDateQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

public sealed record ExportWholesalesSummaryByDateQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<WholesalesSummaryExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Wholesales Summary (By Date).xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed record WholesalesSummaryExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IWholesalesSummaryByDateExportWriter
{
    byte[] Write(WholesalesSummaryByDateDto report);
}

public sealed class ExportWholesalesSummaryByDateHandler(
    IWholesalesSummaryByDateStore store,
    IWholesalesSummaryByDateExportWriter writer)
    : IRequestHandler<ExportWholesalesSummaryByDateQuery, WholesalesSummaryExportResult>
{
    public async Task<WholesalesSummaryExportResult> Handle(
        ExportWholesalesSummaryByDateQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
        var content = writer.Write(report);
        return new WholesalesSummaryExportResult(
            ExportWholesalesSummaryByDateQuery.FileName,
            ExportWholesalesSummaryByDateQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class WholesalesSummaryByDateDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
