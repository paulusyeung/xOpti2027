using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record InvoiceListByInvoiceNoRowDto(
    string RowKind,
    string SortOrder,
    string InvoiceNumber,
    string Date,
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

public sealed record InvoiceListByInvoiceNoDto(
    string TxNumberFrom,
    string TxNumberTo,
    bool IncludePst,
    IReadOnlyList<InvoiceListByInvoiceNoRowDto> Rows,
    decimal TotalSalesAmount,
    decimal TotalGst,
    decimal TotalPst,
    decimal TotalGrossSales,
    decimal TotalDepositToSales,
    decimal TotalPaymentReceived,
    int InvoiceCount,
    int RefundCount,
    decimal AverageGrossSalesPerInvoice);

public interface IInvoiceListByInvoiceNoReportStore
{
    Task<InvoiceListByInvoiceNoDto> QueryAsync(
        string txNumberFrom, string txNumberTo, CancellationToken cancellationToken);
}

public sealed record GetInvoiceListByInvoiceNoQuery(string TxNumberFrom, string TxNumberTo)
    : IQuery<InvoiceListByInvoiceNoDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetInvoiceListByInvoiceNoHandler(IInvoiceListByInvoiceNoReportStore store)
    : IRequestHandler<GetInvoiceListByInvoiceNoQuery, InvoiceListByInvoiceNoDto>
{
    public Task<InvoiceListByInvoiceNoDto> Handle(
        GetInvoiceListByInvoiceNoQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.TxNumberFrom, request.TxNumberTo, cancellationToken);
}

public sealed record ExportInvoiceListByInvoiceNoQuery(string TxNumberFrom, string TxNumberTo)
    : IQuery<InvoiceListByInvoiceNoExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Invoice List (By Invoice No.).xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed record InvoiceListByInvoiceNoExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IInvoiceListByInvoiceNoExportWriter
{
    byte[] Write(InvoiceListByInvoiceNoDto report);
}

public sealed class ExportInvoiceListByInvoiceNoHandler(
    IInvoiceListByInvoiceNoReportStore store,
    IInvoiceListByInvoiceNoExportWriter writer)
    : IRequestHandler<ExportInvoiceListByInvoiceNoQuery, InvoiceListByInvoiceNoExportResult>
{
    public async Task<InvoiceListByInvoiceNoExportResult> Handle(
        ExportInvoiceListByInvoiceNoQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(
            request.TxNumberFrom, request.TxNumberTo, cancellationToken);
        var content = writer.Write(report);
        return new InvoiceListByInvoiceNoExportResult(
            ExportInvoiceListByInvoiceNoQuery.FileName,
            ExportInvoiceListByInvoiceNoQuery.ContentType,
            content);
    }
}

/// <summary>
/// The sample invoice-number range used when the page is first opened or
/// reset (the range printed on the sample report).
/// </summary>
public static class InvoiceListByInvoiceNoDefaults
{
    public const string From = "RC00191305";
    public const string To = "RC00191338";
}
