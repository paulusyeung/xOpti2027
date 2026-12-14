using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record ReceiptsReportRowDto(
    string RowKind,
    string SortOrder,
    string Date,
    string OrderNumber,
    string InvoiceNumber,
    string Particulars,
    decimal DepositToSales,
    decimal BalanceReceived,
    decimal DepositReceived,
    decimal RowTotal);

public sealed record ReceiptsSummaryRowDto(
    string RowKind,
    string SortOrder,
    string Date,
    string DepositMethod,
    decimal OriginalTender,
    decimal EquivalentAmounts,
    decimal ChangeAmounts,
    decimal NetEquivalentTender);

public sealed record ReceiptsReportDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<ReceiptsReportRowDto> Rows,
    IReadOnlyList<ReceiptsSummaryRowDto> SummaryRows,
    decimal TotalDepositToSales,
    decimal TotalBalanceReceived,
    decimal TotalDepositReceived,
    decimal TotalRow);

public interface IReceiptsReportStore
{
    Task<ReceiptsReportDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetReceiptsReportQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<ReceiptsReportDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetReceiptsReportHandler(IReceiptsReportStore store)
    : IRequestHandler<GetReceiptsReportQuery, ReceiptsReportDto>
{
    public Task<ReceiptsReportDto> Handle(
        GetReceiptsReportQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

public sealed record ExportReceiptsReportQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<ReceiptsReportExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Receipts Report.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed record ReceiptsReportExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IReceiptsReportExportWriter
{
    byte[] Write(ReceiptsReportDto report);
}

public sealed class ExportReceiptsReportHandler(
    IReceiptsReportStore store,
    IReceiptsReportExportWriter writer)
    : IRequestHandler<ExportReceiptsReportQuery, ReceiptsReportExportResult>
{
    public async Task<ReceiptsReportExportResult> Handle(
        ExportReceiptsReportQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
        var content = writer.Write(report);
        return new ReceiptsReportExportResult(
            ExportReceiptsReportQuery.FileName,
            ExportReceiptsReportQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class ReceiptsReportDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
