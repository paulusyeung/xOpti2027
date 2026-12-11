using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

public sealed record GetInventorySpecialPurchaseQuery(
    DateOnly DateFrom, DateOnly DateTo, bool IncludeLocal = true)
    : IQuery<InventoryOnHandSummaryDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetInventorySpecialPurchaseHandler(IInventorySpecialPurchaseStore store)
    : IRequestHandler<GetInventorySpecialPurchaseQuery, InventoryOnHandSummaryDto>
{
    public Task<InventoryOnHandSummaryDto> Handle(
        GetInventorySpecialPurchaseQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.DateFrom, request.DateTo, request.IncludeLocal, cancellationToken);
}

public sealed record ExportInventorySpecialPurchaseQuery(
    DateOnly DateFrom, DateOnly DateTo, bool IncludeLocal = true)
    : IQuery<InventorySpecialPurchaseExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Inventory Special Purchase Analysis.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record InventorySpecialPurchaseExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IInventorySpecialPurchaseStore
{
    Task<InventoryOnHandSummaryDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, bool includeLocal, CancellationToken cancellationToken);
}

public interface IInventorySpecialPurchaseExportWriter
{
    byte[] Write(InventoryOnHandSummaryDto report);
}

public sealed class ExportInventorySpecialPurchaseHandler(
    IInventorySpecialPurchaseStore store,
    IInventorySpecialPurchaseExportWriter writer)
    : IRequestHandler<ExportInventorySpecialPurchaseQuery, InventorySpecialPurchaseExportResult>
{
    public async Task<InventorySpecialPurchaseExportResult> Handle(
        ExportInventorySpecialPurchaseQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(
            request.DateFrom, request.DateTo, request.IncludeLocal, cancellationToken);
        var content = writer.Write(report);
        return new InventorySpecialPurchaseExportResult(
            ExportInventorySpecialPurchaseQuery.FileName,
            ExportInventorySpecialPurchaseQuery.ContentType,
            content);
    }
}

/// <summary>The sample report period used when the page is first opened or reset.</summary>
public static class InventorySpecialPurchaseDefaults
{
    public static DateOnly From => new(2019, 1, 1);
    public static DateOnly To => new(2019, 12, 31);
}

public static class InventorySpecialPurchaseTabs
{
    public const string Together = "together";
    public const string Separately = "separately";
    public const string Brands = "brands";
}
