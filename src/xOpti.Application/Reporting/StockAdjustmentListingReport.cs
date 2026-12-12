using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record StockAdjustmentListingRowDto(
    string RowKind,
    string SortOrder,
    string Sku,
    string Date,
    string AdjustmentNumber,
    string ReferenceNumber,
    string StaffCode,
    string Particulars,
    string Particular,
    decimal Quantity,
    decimal Amount);

public sealed record StockAdjustmentListingDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<StockAdjustmentListingRowDto> Rows,
    decimal TotalQuantity,
    decimal TotalAmount);

public interface IStockAdjustmentListingStore
{
    Task<StockAdjustmentListingDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetStockAdjustmentListingQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<StockAdjustmentListingDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetStockAdjustmentListingHandler(IStockAdjustmentListingStore store)
    : IRequestHandler<GetStockAdjustmentListingQuery, StockAdjustmentListingDto>
{
    public Task<StockAdjustmentListingDto> Handle(
        GetStockAdjustmentListingQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

public sealed record ExportStockAdjustmentListingQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<StockAdjustmentListingExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Stock Adjustment.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record StockAdjustmentListingExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IStockAdjustmentListingExportWriter
{
    byte[] Write(StockAdjustmentListingDto report);
}

public sealed class ExportStockAdjustmentListingHandler(
    IStockAdjustmentListingStore store,
    IStockAdjustmentListingExportWriter writer)
    : IRequestHandler<ExportStockAdjustmentListingQuery, StockAdjustmentListingExportResult>
{
    public async Task<StockAdjustmentListingExportResult> Handle(
        ExportStockAdjustmentListingQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
        var content = writer.Write(report);
        return new StockAdjustmentListingExportResult(
            ExportStockAdjustmentListingQuery.FileName,
            ExportStockAdjustmentListingQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class StockAdjustmentListingDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
