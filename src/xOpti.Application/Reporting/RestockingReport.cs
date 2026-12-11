using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record RestockingReportRowDto(
    string RowKind,
    string SortOrder,
    string Number,
    string Date,
    string StaffCode,
    string InvoiceNumber,
    string Customer,
    string Particular,
    string Sku,
    decimal Quantity,
    decimal UnitCost,
    decimal CostAmounts);

public sealed record RestockingReportDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<RestockingReportRowDto> Rows,
    decimal TotalQuantity,
    decimal TotalCost);

public interface IRestockingReportStore
{
    Task<RestockingReportDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetRestockingReportQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<RestockingReportDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetRestockingReportHandler(IRestockingReportStore store)
    : IRequestHandler<GetRestockingReportQuery, RestockingReportDto>
{
    public Task<RestockingReportDto> Handle(
        GetRestockingReportQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

public sealed record ExportRestockingReportQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<RestockingReportExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Re-stocking Report.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record RestockingReportExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IRestockingReportExportWriter
{
    byte[] Write(RestockingReportDto report);
}

public sealed class ExportRestockingReportHandler(
    IRestockingReportStore store,
    IRestockingReportExportWriter writer)
    : IRequestHandler<ExportRestockingReportQuery, RestockingReportExportResult>
{
    public async Task<RestockingReportExportResult> Handle(
        ExportRestockingReportQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
        var content = writer.Write(report);
        return new RestockingReportExportResult(
            ExportRestockingReportQuery.FileName,
            ExportRestockingReportQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class RestockingReportDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
