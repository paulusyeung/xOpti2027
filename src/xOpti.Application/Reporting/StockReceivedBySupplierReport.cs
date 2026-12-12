using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record StockReceivedBySupplierSummaryRowDto(
    string SortOrder,
    string SupplierName,
    decimal Quantity,
    decimal NetPurchase,
    decimal AllTax,
    decimal Freight,
    decimal GrossPurchase);

public sealed record StockReceivedBySupplierDto(
    DateOnly DateFrom,
    DateOnly DateTo,
    string? SupplierCode,
    string? SupplierName,
    IReadOnlyList<StockReceivedListingRowDto> DetailRows,
    IReadOnlyList<StockReceivedBySupplierSummaryRowDto> SummaryRows,
    decimal TotalQuantity,
    decimal TotalNetPurchase,
    decimal TotalAllTax,
    decimal TotalFreight,
    decimal TotalGrossPurchase);

public interface IStockReceivedBySupplierStore
{
    Task<StockReceivedBySupplierDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, string? supplierCode,
        CancellationToken cancellationToken);
}

public sealed record GetStockReceivedBySupplierQuery(
    DateOnly DateFrom, DateOnly DateTo, string? SupplierCode = null)
    : IQuery<StockReceivedBySupplierDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetStockReceivedBySupplierHandler(IStockReceivedBySupplierStore store)
    : IRequestHandler<GetStockReceivedBySupplierQuery, StockReceivedBySupplierDto>
{
    public Task<StockReceivedBySupplierDto> Handle(
        GetStockReceivedBySupplierQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(
            request.DateFrom, request.DateTo, request.SupplierCode, cancellationToken);
}

public sealed record ExportStockReceivedBySupplierQuery(
    DateOnly DateFrom, DateOnly DateTo, string? SupplierCode = null)
    : IQuery<StockReceivedBySupplierExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Stock Received (By Supplier).xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record StockReceivedBySupplierExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IStockReceivedBySupplierExportWriter
{
    byte[] Write(StockReceivedBySupplierDto report);
}

public sealed class ExportStockReceivedBySupplierHandler(
    IStockReceivedBySupplierStore store,
    IStockReceivedBySupplierExportWriter writer)
    : IRequestHandler<ExportStockReceivedBySupplierQuery, StockReceivedBySupplierExportResult>
{
    public async Task<StockReceivedBySupplierExportResult> Handle(
        ExportStockReceivedBySupplierQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(
            request.DateFrom, request.DateTo, request.SupplierCode, cancellationToken);
        var content = writer.Write(report);
        return new StockReceivedBySupplierExportResult(
            ExportStockReceivedBySupplierQuery.FileName,
            ExportStockReceivedBySupplierQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class StockReceivedBySupplierDefaults
{
    public static DateOnly From => new(2019, 12, 1);
    public static DateOnly To => new(2019, 12, 31);
}

public static class StockReceivedBySupplierTabs
{
    public const string Detail = "detail";
    public const string Summary = "summary";
}
