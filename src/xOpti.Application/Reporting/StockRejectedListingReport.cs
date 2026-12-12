using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record StockRejectedListingRowDto(
    string RowKind,
    string SortOrder,
    string Date,
    string RejectNumber,
    string StaffCode,
    string PurchaseNumber,
    string SupplierName,
    string Particular,
    string Sku,
    decimal Quantity,
    decimal UnitCost,
    decimal NetAmount,
    decimal Gst,
    decimal Pst,
    decimal GrossAmount);

public sealed record StockRejectedListingDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<StockRejectedListingRowDto> Rows,
    decimal TotalQuantity,
    decimal TotalNetAmount,
    decimal TotalGst,
    decimal TotalPst,
    decimal TotalGrossAmount);

public interface IStockRejectedListingStore
{
    Task<StockRejectedListingDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetStockRejectedListingQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<StockRejectedListingDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetStockRejectedListingHandler(IStockRejectedListingStore store)
    : IRequestHandler<GetStockRejectedListingQuery, StockRejectedListingDto>
{
    public Task<StockRejectedListingDto> Handle(
        GetStockRejectedListingQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

public sealed record ExportStockRejectedListingQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<StockRejectedListingExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Stock Rejected.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record StockRejectedListingExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IStockRejectedListingExportWriter
{
    byte[] Write(StockRejectedListingDto report);
}

public sealed class ExportStockRejectedListingHandler(
    IStockRejectedListingStore store,
    IStockRejectedListingExportWriter writer)
    : IRequestHandler<ExportStockRejectedListingQuery, StockRejectedListingExportResult>
{
    public async Task<StockRejectedListingExportResult> Handle(
        ExportStockRejectedListingQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
        var content = writer.Write(report);
        return new StockRejectedListingExportResult(
            ExportStockRejectedListingQuery.FileName,
            ExportStockRejectedListingQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class StockRejectedListingDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
