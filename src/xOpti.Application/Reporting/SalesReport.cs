using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record SalesReportRowDto(
    string RowKind,
    string SortOrder,
    string Date,
    string InvoiceNumber,
    string StaffCode,
    string OrderNumber,
    string Particulars,
    IReadOnlyList<string> Skus,
    decimal SalesAmount,
    decimal Gst,
    decimal Pst,
    decimal GrossSales,
    decimal DepositToSales,
    decimal PaymentReceived);

public sealed record SalesReportDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<SalesReportRowDto> Rows,
    decimal TotalSalesAmount,
    decimal TotalGst,
    decimal TotalPst,
    decimal TotalGrossSales,
    decimal TotalDepositToSales,
    decimal TotalPaymentReceived,
    int InvoiceCount,
    int RefundCount,
    decimal AverageGrossSalesPerInvoice);

public interface ISalesReportStore
{
    Task<SalesReportDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetSalesReportQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<SalesReportDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetSalesReportHandler(ISalesReportStore store)
    : IRequestHandler<GetSalesReportQuery, SalesReportDto>
{
    public Task<SalesReportDto> Handle(
        GetSalesReportQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

public sealed record ExportSalesReportQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<SalesReportExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Sales Report.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed record SalesReportExportResult(
    string FileName, string ContentType, byte[] Content);

public interface ISalesReportExportWriter
{
    byte[] Write(SalesReportDto report);
}

public sealed class ExportSalesReportHandler(
    ISalesReportStore store,
    ISalesReportExportWriter writer)
    : IRequestHandler<ExportSalesReportQuery, SalesReportExportResult>
{
    public async Task<SalesReportExportResult> Handle(
        ExportSalesReportQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
        var content = writer.Write(report);
        return new SalesReportExportResult(
            ExportSalesReportQuery.FileName,
            ExportSalesReportQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class SalesReportDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
