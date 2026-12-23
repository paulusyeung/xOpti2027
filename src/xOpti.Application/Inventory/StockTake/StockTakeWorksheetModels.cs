namespace xOpti.Application.Inventory.StockTake;

/// <summary>
/// Status codes actually written by the legacy Stock Take form
/// (matching invt_st_status and invt_st_header.status in the migrated database).
/// Statuses Updated and Deleted are terminal.
/// </summary>
public static class StockTakeWorksheetStatus
{
    public const short Empty = 0;
    public const short Edit = 1;
    public const short Printed = 2;
    public const short Updated = 3;
    public const short Deleted = 4;

    public static string Label(short status) => status switch
    {
        Edit => "Edit",
        Printed => "Printed",
        Updated => "Updated",
        Deleted => "Deleted",
        _ => "Empty",
    };

    public static bool IsTerminal(short status) => status is Updated or Deleted;
}

public sealed record StockTakeWorksheetDto(
    int Id, string Name, short Status, string StatusText,
    DateTime? DateOfCreation, DateTime? DateOfUpdate, DateTime? DateOfPurge,
    int RowCount);

public sealed record StockTakeWorksheetListPage(
    IReadOnlyList<StockTakeWorksheetDto> Items, int Total);

public sealed record StockTakeWorksheetRowDto(
    string Sku,
    string Department, string ClassCode, string Class, string Category, string Supplier, string Brand,
    string Model, string Color, string Size, int? Bridge, int? Temple,
    double? Sphere, double? Cylinder, double? BaseCurve, double? Diameter,
    string Material, decimal RetailPrice,
    double ComputerQty, double? PhysicalQty, double? DiffQty, decimal AverageCost);

public sealed record StockTakeWorksheetPageDto(
    int HeaderId, string Name, short Status, string StatusText, int TotalRows,
    int Skip, IReadOnlyList<StockTakeWorksheetRowDto> Rows);

public sealed record StockTakeSkuFilter(
    string? DepartmentCode = null, string? ClassCode = null, string? ClassCode2 = null,
    string? CategoryCode = null, string? SupplierCode = null, string? BrandCode = null,
    string? Model = null);

public sealed record StockTakeImportErrorDto(
    int Row, string Sku, int Qty, int Status, string Reason);

public sealed record StockTakeImportSelectResult(
    int HeaderId, int TotalLines, int Accepted, int Rejected,
    IReadOnlyList<StockTakeImportErrorDto> Errors);

public sealed record StockTakeImportWriteResult(
    int HeaderId, int AppliedRows, int TotalCounted);

public sealed record StockTakeWorksheetUpdateResult(
    int HeaderId, string TxNumber, int VarianceRows, int TotalDifference);

public sealed record StockTakeVarianceLine(string Sku, int Quantity);

public sealed record StockTakeFilterOption(string Code, string Name);

public interface IStockTakeWorksheetStore
{
    Task<StockTakeWorksheetListPage> ListWorksheetsAsync(
        string? search, int page, int pageSize, string? sortBy, string? sortDirection,
        CancellationToken ct);

    Task<StockTakeWorksheetDto?> GetWorksheetAsync(int headerId, CancellationToken ct);

    Task<StockTakeWorksheetPageDto> GetRowsAsync(
        int headerId, string? search, string? findBy, bool diffOnly,
        int skip, int take, CancellationToken ct);

    Task<int> CreateWorksheetAsync(string name, DateTime now, CancellationToken ct);

    Task<int> AddSkusAsync(int headerId, StockTakeSkuFilter filter, CancellationToken ct);

    Task<StockTakeWorksheetRowDto?> SetPhysicalQtyAsync(
        int headerId, string sku, double physicalQty, CancellationToken ct);

    Task SetStatusAsync(int headerId, short status, DateTime now, CancellationToken ct);

    Task<StockTakeImportSelectResult> SelectImportFileAsync(
        int headerId, string content, CancellationToken ct);

    Task<IReadOnlyList<StockTakeImportErrorDto>> GetImportErrorsAsync(
        int headerId, CancellationToken ct);

    Task<StockTakeImportWriteResult> WriteImportAsync(int headerId, CancellationToken ct);

    Task<IReadOnlyList<StockTakeVarianceLine>> VarianceLinesAsync(
        int headerId, CancellationToken ct);

    Task<IReadOnlyList<StockTakeReportRowDto>> ReportRowsAsync(
        int headerId, string report, CancellationToken ct);

    Task<IReadOnlyList<StockTakeFilterOption>> FilterOptionsAsync(
        string kind, StockTakeSkuFilter filter, CancellationToken ct);
}

public sealed record StockTakeReportRowDto(
    string Sku, string Department, string ClassCode, string Class, string Category, string Supplier,
    string Brand, string Material, string Model, string Color, string Size,
    double? Sphere, double? Cylinder, double? BaseCurve, double? Diameter,
    decimal RetailPrice, decimal AverageCost,
    double ComputerQty, double? PhysicalQty, double? DiffQty);
