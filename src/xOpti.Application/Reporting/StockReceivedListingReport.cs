using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record StockReceivedListingRowDto(
    string RowKind,
    string SortOrder,
    string Date,
    string ReceivedNumber,
    string StaffCode,
    string InvoiceNumber,
    string PurchaseNumber,
    string SupplierName,
    string Particular,
    string Sku,
    decimal Quantity,
    decimal UnitLsp,
    decimal UnitCost,
    decimal NetPurchase,
    decimal AllTax,
    decimal Freight,
    decimal GrossPurchase);

public sealed record StockReceivedListingDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    IReadOnlyList<StockReceivedListingRowDto> Rows,
    decimal TotalQuantity,
    decimal TotalNetPurchase,
    decimal TotalAllTax,
    decimal TotalFreight,
    decimal TotalGrossPurchase);

public interface IStockReceivedListingStore
{
    Task<StockReceivedListingDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken);
}

public sealed record GetStockReceivedListingQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<StockReceivedListingDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetStockReceivedListingHandler(IStockReceivedListingStore store)
    : IRequestHandler<GetStockReceivedListingQuery, StockReceivedListingDto>
{
    public Task<StockReceivedListingDto> Handle(
        GetStockReceivedListingQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
}

public sealed record ExportStockReceivedListingQuery(DateOnly DateFrom, DateOnly DateTo)
    : IQuery<StockReceivedListingExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Stock Received.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record StockReceivedListingExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IStockReceivedListingExportWriter
{
    byte[] Write(StockReceivedListingDto report);
}

public sealed class ExportStockReceivedListingHandler(
    IStockReceivedListingStore store,
    IStockReceivedListingExportWriter writer)
    : IRequestHandler<ExportStockReceivedListingQuery, StockReceivedListingExportResult>
{
    public async Task<StockReceivedListingExportResult> Handle(
        ExportStockReceivedListingQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(request.DateFrom, request.DateTo, cancellationToken);
        var content = writer.Write(report);
        return new StockReceivedListingExportResult(
            ExportStockReceivedListingQuery.FileName,
            ExportStockReceivedListingQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class StockReceivedListingDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}
