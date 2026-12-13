using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record InvoiceListByDateRowDto(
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

public sealed record InvoiceListByDateDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<InvoiceListByDateRowDto> Rows,
    decimal TotalSalesAmount,
    decimal TotalGst,
    decimal TotalPst,
    decimal TotalGrossSales,
    decimal TotalDepositToSales,
    decimal TotalPaymentReceived,
    int InvoiceCount,
    int RefundCount,
    decimal AverageGrossSalesPerInvoice);

public interface IInvoiceListByDateReportStore
{
    Task<InvoiceListByDateDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetInvoiceListByDateQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<InvoiceListByDateDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetInvoiceListByDateHandler(IInvoiceListByDateReportStore store)
    : IRequestHandler<GetInvoiceListByDateQuery, InvoiceListByDateDto>
{
    public Task<InvoiceListByDateDto> Handle(
        GetInvoiceListByDateQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

public sealed record ExportInvoiceListByDateQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<InvoiceListByDateExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Invoice List (By Date).xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed record InvoiceListByDateExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IInvoiceListByDateExportWriter
{
    byte[] Write(InvoiceListByDateDto report);
}

public sealed class ExportInvoiceListByDateHandler(
    IInvoiceListByDateReportStore store,
    IInvoiceListByDateExportWriter writer)
    : IRequestHandler<ExportInvoiceListByDateQuery, InvoiceListByDateExportResult>
{
    public async Task<InvoiceListByDateExportResult> Handle(
        ExportInvoiceListByDateQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
        var content = writer.Write(report);
        return new InvoiceListByDateExportResult(
            ExportInvoiceListByDateQuery.FileName,
            ExportInvoiceListByDateQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class InvoiceListByDateDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
