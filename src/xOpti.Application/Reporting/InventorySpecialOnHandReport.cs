using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Reporting;

namespace xOpti.Application.Reporting;

public sealed record GetInventorySpecialOnHandQuery(
    bool IncludeLocal = true, bool IncludeLsp = false)
    : IQuery<InventoryOnHandSummaryDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetInventorySpecialOnHandHandler(IInventorySpecialOnHandStore store)
    : IRequestHandler<GetInventorySpecialOnHandQuery, InventoryOnHandSummaryDto>
{
    public Task<InventoryOnHandSummaryDto> Handle(
        GetInventorySpecialOnHandQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.IncludeLocal, request.IncludeLsp, cancellationToken);
}

public sealed record ExportInventorySpecialOnHandQuery(
    bool IncludeLocal = true, bool IncludeLsp = false)
    : IQuery<InventorySpecialOnHandExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Inventory Special On Hand Analysis.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record InventorySpecialOnHandExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IInventorySpecialOnHandStore
{
    Task<InventoryOnHandSummaryDto> QueryAsync(
        bool includeLocal, bool includeLsp, CancellationToken cancellationToken);
}

public interface IInventorySpecialOnHandExportWriter
{
    byte[] Write(InventoryOnHandSummaryDto report);
}

public sealed class ExportInventorySpecialOnHandHandler(
    IInventorySpecialOnHandStore store,
    IInventorySpecialOnHandExportWriter writer)
    : IRequestHandler<ExportInventorySpecialOnHandQuery, InventorySpecialOnHandExportResult>
{
    public async Task<InventorySpecialOnHandExportResult> Handle(
        ExportInventorySpecialOnHandQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(
            request.IncludeLocal, request.IncludeLsp, cancellationToken);
        var content = writer.Write(report);
        return new InventorySpecialOnHandExportResult(
            ExportInventorySpecialOnHandQuery.FileName,
            ExportInventorySpecialOnHandQuery.ContentType,
            content);
    }
}

public static class InventorySpecialOnHandTabs
{
    public const string Together = "together";
    public const string Separately = "separately";
    public const string Brands = "brands";
}
