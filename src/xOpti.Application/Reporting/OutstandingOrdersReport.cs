using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record OutstandingOrdersRowDto(
    string RowKind,
    string SortOrder,
    string OrderNumber,
    string Date,
    string Particulars,
    IReadOnlyList<string> Skus,
    string CustomerName,
    string HomePhone,
    string OfficePhone,
    string DepositMethod,
    decimal GrossSales,
    decimal DepositReceived,
    decimal BalanceDue);

public sealed record OutstandingOrdersDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<OutstandingOrdersRowDto> Rows,
    decimal TotalGrossSales,
    decimal TotalDepositReceived,
    decimal TotalBalanceDue,
    int OrderCount,
    decimal AverageGrossSalesPerOrder);

public interface IOutstandingOrdersReportStore
{
    Task<OutstandingOrdersDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetOutstandingOrdersQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<OutstandingOrdersDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed class GetOutstandingOrdersHandler(IOutstandingOrdersReportStore store)
    : IRequestHandler<GetOutstandingOrdersQuery, OutstandingOrdersDto>
{
    public Task<OutstandingOrdersDto> Handle(
        GetOutstandingOrdersQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

public sealed record ExportOutstandingOrdersQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<OutstandingOrdersExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    // Legacy report name uses the (misspelled) file name "Outstnading".
    public const string FileName = "Outstanding Orders on hand.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.ReportFinancial };
}

public sealed record OutstandingOrdersExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IOutstandingOrdersExportWriter
{
    byte[] Write(OutstandingOrdersDto report);
}

public sealed class ExportOutstandingOrdersHandler(
    IOutstandingOrdersReportStore store,
    IOutstandingOrdersExportWriter writer)
    : IRequestHandler<ExportOutstandingOrdersQuery, OutstandingOrdersExportResult>
{
    public async Task<OutstandingOrdersExportResult> Handle(
        ExportOutstandingOrdersQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
        var content = writer.Write(report);
        return new OutstandingOrdersExportResult(
            ExportOutstandingOrdersQuery.FileName,
            ExportOutstandingOrdersQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class OutstandingOrdersDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
