using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record ExceptionalSalesRowDto(
    string RowKind,
    string SortOrder,
    string InvoiceNumber,
    string Date,
    string StaffCode,
    string OrderNumber,
    string CustomerName,
    string Particulars,
    string Sku,
    decimal Units,
    decimal SalesAmount,
    decimal CostAmounts,
    decimal Margin,
    decimal MarginPct);

public sealed record ExceptionalSalesDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    decimal PctBelow,
    decimal PctAbove,
    IReadOnlyList<ExceptionalSalesRowDto> Rows,
    int RecordsPrinted);

public interface IExceptionalSalesReportStore
{
    Task<ExceptionalSalesDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, decimal pctBelow, decimal pctAbove,
        CancellationToken cancellationToken);
}

public sealed record GetExceptionalSalesReportQuery(
    DateOnly DateFrom, DateOnly DateTo, decimal PctBelow, decimal PctAbove)
    : IQuery<ExceptionalSalesDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetExceptionalSalesReportHandler(IExceptionalSalesReportStore store)
    : IRequestHandler<GetExceptionalSalesReportQuery, ExceptionalSalesDto>
{
    public Task<ExceptionalSalesDto> Handle(
        GetExceptionalSalesReportQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(
            request.DateFrom, request.DateTo, request.PctBelow, request.PctAbove,
            cancellationToken);
}

public sealed record ExportExceptionalSalesReportQuery(
    DateOnly DateFrom, DateOnly DateTo, decimal PctBelow, decimal PctAbove)
    : IQuery<ExceptionalSalesExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Exceptional Sales Report.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed record ExceptionalSalesExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IExceptionalSalesExportWriter
{
    byte[] Write(ExceptionalSalesDto report);
}

public sealed class ExportExceptionalSalesReportHandler(
    IExceptionalSalesReportStore store,
    IExceptionalSalesExportWriter writer)
    : IRequestHandler<ExportExceptionalSalesReportQuery, ExceptionalSalesExportResult>
{
    public async Task<ExceptionalSalesExportResult> Handle(
        ExportExceptionalSalesReportQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(
            request.DateFrom, request.DateTo, request.PctBelow, request.PctAbove,
            cancellationToken);
        var content = writer.Write(report);
        return new ExceptionalSalesExportResult(
            ExportExceptionalSalesReportQuery.FileName,
            ExportExceptionalSalesReportQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period and margin thresholds used when the page is first opened or reset.</summary>
public static class ExceptionalSalesDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
    public const decimal PctBelow = 30m;
    public const decimal PctAbove = 80m;
}
