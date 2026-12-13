using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record DailyCashReceiptsRowDto(
    string RowKind,
    string SortOrder,
    string Date,
    string InvoiceNumber,
    string OrderNumber,
    string StaffCode,
    string Particulars,
    decimal Sales,
    decimal Gst,
    decimal Pst,
    decimal GrossSales,
    decimal DepositToSales,
    decimal BalanceReceived,
    decimal DepositReceived,
    decimal RowTotal);

public sealed record DailyCashReceiptsDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<DailyCashReceiptsRowDto> Rows,
    decimal TotalSales,
    decimal TotalGst,
    decimal TotalPst,
    decimal TotalGrossSales,
    decimal TotalDepositToSales,
    decimal TotalBalanceReceived,
    decimal TotalDepositReceived,
    decimal TotalRow,
    decimal NetSales);

public interface IDailyCashReceiptsStore
{
    Task<DailyCashReceiptsDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetDailyCashReceiptsQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<DailyCashReceiptsDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetDailyCashReceiptsHandler(IDailyCashReceiptsStore store)
    : IRequestHandler<GetDailyCashReceiptsQuery, DailyCashReceiptsDto>
{
    public Task<DailyCashReceiptsDto> Handle(
        GetDailyCashReceiptsQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

public sealed record ExportDailyCashReceiptsQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<DailyCashReceiptsExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Daily Cash Receipts.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed record DailyCashReceiptsExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IDailyCashReceiptsExportWriter
{
    byte[] Write(DailyCashReceiptsDto report);
}

public sealed class ExportDailyCashReceiptsHandler(
    IDailyCashReceiptsStore store,
    IDailyCashReceiptsExportWriter writer)
    : IRequestHandler<ExportDailyCashReceiptsQuery, DailyCashReceiptsExportResult>
{
    public async Task<DailyCashReceiptsExportResult> Handle(
        ExportDailyCashReceiptsQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
        var content = writer.Write(report);
        return new DailyCashReceiptsExportResult(
            ExportDailyCashReceiptsQuery.FileName,
            ExportDailyCashReceiptsQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class DailyCashReceiptsDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
