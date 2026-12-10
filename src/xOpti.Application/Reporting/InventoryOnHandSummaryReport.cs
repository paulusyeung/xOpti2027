using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

/// <summary>One measure line of an Inventory On Hand Summary cross-tab.</summary>
public sealed record InventoryOnHandSummaryRowDto(
    string RowCode,
    string RowName,
    string Measure,
    IReadOnlyDictionary<string, decimal> Values,
    decimal Total);

public sealed record InventoryOnHandSummaryColumnDto(string Code, string Name);

public sealed record InventoryOnHandSummaryTabDto(
    string Key,
    string Title,
    IReadOnlyList<InventoryOnHandSummaryColumnDto> Columns,
    IReadOnlyList<InventoryOnHandSummaryRowDto> Rows);

public sealed record InventoryOnHandSummaryDto(
    IReadOnlyList<InventoryOnHandSummaryTabDto> Tabs,
    bool IncludeLsp);

public interface IInventoryOnHandSummaryStore
{
    Task<InventoryOnHandSummaryDto> QueryAsync(
        bool includeLsp, CancellationToken cancellationToken);
}

public sealed record GetInventoryOnHandSummaryQuery(bool IncludeLsp = false)
    : IQuery<InventoryOnHandSummaryDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetInventoryOnHandSummaryHandler(IInventoryOnHandSummaryStore store)
    : IRequestHandler<GetInventoryOnHandSummaryQuery, InventoryOnHandSummaryDto>
{
    public Task<InventoryOnHandSummaryDto> Handle(
        GetInventoryOnHandSummaryQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(request.IncludeLsp, cancellationToken);
}

public sealed record ExportInventoryOnHandSummaryQuery(bool IncludeLsp = false)
    : IQuery<InventoryOnHandSummaryExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Inventory On Hand Summary.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed record InventoryOnHandSummaryExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IInventoryOnHandSummaryExportWriter
{
    byte[] Write(InventoryOnHandSummaryDto report);
}

public sealed class ExportInventoryOnHandSummaryHandler(
    IInventoryOnHandSummaryStore store,
    IInventoryOnHandSummaryExportWriter writer)
    : IRequestHandler<ExportInventoryOnHandSummaryQuery, InventoryOnHandSummaryExportResult>
{
    public async Task<InventoryOnHandSummaryExportResult> Handle(
        ExportInventoryOnHandSummaryQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAsync(request.IncludeLsp, cancellationToken);
        var content = writer.Write(report);
        return new InventoryOnHandSummaryExportResult(
            ExportInventoryOnHandSummaryQuery.FileName,
            ExportInventoryOnHandSummaryQuery.ContentType,
            content);
    }
}

/// <summary>Measure labels shared by the grid and the worksheets.</summary>
public static class InventoryOnHandMeasures
{
    public const string Quantity = "*** Quantity";
    public const string Cost = "$ Dollars Cost";
    public const string Lsp = "$ Dollars LSP";

    public static IReadOnlyList<string> Labels(bool includeLsp) =>
        includeLsp ? new[] { Quantity, Cost, Lsp } : new[] { Quantity, Cost };
}

/// <summary>The three legacy cross-tabs: all departments, then each sales department.</summary>
public static class InventoryOnHandTabs
{
    public const string All = "all";
    public const string Accessories = "accessories";
    public const string Glasses = "glasses";
}
