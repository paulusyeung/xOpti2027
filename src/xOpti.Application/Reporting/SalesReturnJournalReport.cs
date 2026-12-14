using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record SalesReturnJournalRowDto(
    string RowKind,
    string SortOrder,
    string Date,
    string StaffCode,
    string ReturnNumber,
    string ReferenceNumber,
    string Particulars,
    decimal Sales,
    decimal Gst,
    decimal Pst,
    decimal GrossSales,
    decimal DepositToSales,
    decimal RefundSales,
    decimal AdvancedDeposit);

public sealed record SalesReturnJournalDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<SalesReturnJournalRowDto> Rows,
    decimal TotalSales,
    decimal TotalGst,
    decimal TotalPst,
    decimal TotalGrossSales,
    decimal TotalDepositToSales,
    decimal TotalRefundSales,
    decimal TotalAdvancedDeposit);

public interface ISalesReturnJournalReportStore
{
    Task<SalesReturnJournalDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetSalesReturnJournalQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<SalesReturnJournalDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetSalesReturnJournalHandler(ISalesReturnJournalReportStore store)
    : IRequestHandler<GetSalesReturnJournalQuery, SalesReturnJournalDto>
{
    public Task<SalesReturnJournalDto> Handle(
        GetSalesReturnJournalQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

public sealed record ExportSalesReturnJournalQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<SalesReturnJournalExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Sales Return Journal.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed record SalesReturnJournalExportResult(
    string FileName, string ContentType, byte[] Content);

public interface ISalesReturnJournalExportWriter
{
    byte[] Write(SalesReturnJournalDto report);
}

public sealed class ExportSalesReturnJournalHandler(
    ISalesReturnJournalReportStore store,
    ISalesReturnJournalExportWriter writer)
    : IRequestHandler<ExportSalesReturnJournalQuery, SalesReturnJournalExportResult>
{
    public async Task<SalesReturnJournalExportResult> Handle(
        ExportSalesReturnJournalQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
        var content = writer.Write(report);
        return new SalesReturnJournalExportResult(
            ExportSalesReturnJournalQuery.FileName,
            ExportSalesReturnJournalQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class SalesReturnJournalDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
