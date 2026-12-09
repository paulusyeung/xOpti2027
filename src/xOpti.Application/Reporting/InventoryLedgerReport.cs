using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

/// <summary>
/// One SKU (parent) of the legacy Report &gt; Inventory &gt; Inventory Ledger.
/// The transaction lines are loaded on demand when a parent row is expanded.
/// </summary>
public sealed record InventoryLedgerRowDto(
    string Sku,
    string? DepartmentName,
    string? ClassName,
    string? CategoryName,
    string? SupplierName,
    string? BrandDescription,
    string? Model,
    string? Color,
    string? Size,
    string? MaterialDescription,
    string? Description,
    int QtyOnHand,
    decimal AverageCost,
    decimal CurrentValue,
    int ReorderLevel,
    int ReorderQty,
    int SaleOrderQty,
    int HoldQty,
    string? LastIssued,
    string? LastReceived);

/// <summary>
/// One movement line (child) of an inventory ledger SKU. The brought-forward
/// balance is the first row so the running on-hand column starts from it.
/// </summary>
public sealed record InventoryLedgerLineDto(
    string Date,
    string Type,
    string TxNumber,
    string? Reference,
    int Quantity,
    decimal NetCost,
    decimal Amount,
    int OnHandQuantity,
    decimal OnHandAverageCost,
    decimal OnHandAmount);

public sealed record InventoryLedgerSelectionNamesDto(
    string? DepartmentName,
    string? ClassName,
    string? CategoryName);

public sealed record InventoryLedgerPageDto(
    IReadOnlyList<InventoryLedgerRowDto> Items,
    int TotalCount);

public sealed record InventoryLedgerDetailDto(
    string Sku,
    IReadOnlyList<InventoryLedgerLineDto> Lines);

public interface IInventoryLedgerStore
{
    Task<InventoryLedgerPageDto> QueryAsync(
        string? department,
        string? classCode,
        string? category,
        bool excludeZero,
        string? lastReceivedBefore,
        int page,
        int pageSize,
        string? sortBy,
        string? sortDirection,
        CancellationToken cancellationToken);

    Task<InventoryLedgerDetailDto?> GetLinesAsync(
        string sku, CancellationToken cancellationToken);

    /// <summary>All matching parents with their lines, for the PDF export.</summary>
    /// <summary>Descriptive names of the selected codes, for the PDF subtitle.</summary>
    Task<InventoryLedgerSelectionNamesDto> GetSelectionNamesAsync(
        string? department, string? classCode, string? category,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<(InventoryLedgerRowDto Parent, IReadOnlyList<InventoryLedgerLineDto> Lines)>>
        QueryWithLinesAsync(
            string? department,
            string? classCode,
            string? category,
            bool excludeZero,
            string? lastReceivedBefore,
            string? sortBy,
            string? sortDirection,
            int maxSkus,
            CancellationToken cancellationToken);
}

public sealed record GetInventoryLedgerQuery(
    string? Department = null,
    string? Class = null,
    string? Category = null,
    bool ExcludeZero = false,
    string? LastReceivedBefore = null,
    int Page = 1,
    int PageSize = 50,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<InventoryLedgerPageDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetInventoryLedgerQueryValidator : AbstractValidator<GetInventoryLedgerQuery>
{
    public GetInventoryLedgerQueryValidator()
    {
        RuleFor(x => x.Department).MaximumLength(2);
        RuleFor(x => x.Class).MaximumLength(2);
        RuleFor(x => x.Category).MaximumLength(2);
        RuleFor(x => x.LastReceivedBefore).Matches(@"^\d{4}-\d{2}-\d{2}$")
            .When(x => x.LastReceivedBefore is not null);
        RuleFor(x => x.Page).GreaterThan(0);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
        RuleFor(x => x.SortBy).MaximumLength(40);
        RuleFor(x => x.SortDirection).Must(value =>
            value is null || value.Equals("asc", StringComparison.OrdinalIgnoreCase)
            || value.Equals("desc", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class GetInventoryLedgerHandler(IInventoryLedgerStore store)
    : IRequestHandler<GetInventoryLedgerQuery, InventoryLedgerPageDto>
{
    public Task<InventoryLedgerPageDto> Handle(
        GetInventoryLedgerQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(
            request.Department, request.Class, request.Category,
            request.ExcludeZero, request.LastReceivedBefore,
            request.Page, request.PageSize, request.SortBy, request.SortDirection,
            cancellationToken);
}

public sealed record GetInventoryLedgerLinesQuery(string Sku)
    : IQuery<InventoryLedgerDetailDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetInventoryLedgerLinesQueryValidator
    : AbstractValidator<GetInventoryLedgerLinesQuery>
{
    public GetInventoryLedgerLinesQueryValidator() => RuleFor(x => x.Sku).NotEmpty().MaximumLength(13);
}

public sealed class GetInventoryLedgerLinesHandler(IInventoryLedgerStore store)
    : IRequestHandler<GetInventoryLedgerLinesQuery, InventoryLedgerDetailDto>
{
    public async Task<InventoryLedgerDetailDto> Handle(
        GetInventoryLedgerLinesQuery request, CancellationToken cancellationToken) =>
        await store.GetLinesAsync(request.Sku, cancellationToken)
        ?? throw new ValidationFailedException(new[]
        {
            new ValidationFieldError("Sku", "not-found", $"SKU '{request.Sku}' was not found."),
        });
}

public sealed record ExportInventoryLedgerQuery(
    string? Department = null,
    string? Class = null,
    string? Category = null,
    bool ExcludeZero = false,
    string? LastReceivedBefore = null,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<InventoryLedgerExportResult>, IHasPermissions
{
    public const string ContentType = "application/pdf";
    public const string FileName = "Inventory Ledger.pdf";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class ExportInventoryLedgerQueryValidator
    : AbstractValidator<ExportInventoryLedgerQuery>
{
    public ExportInventoryLedgerQueryValidator()
    {
        RuleFor(x => x.Department).MaximumLength(2);
        RuleFor(x => x.Class).MaximumLength(2);
        RuleFor(x => x.Category).MaximumLength(2);
        RuleFor(x => x.LastReceivedBefore).Matches(@"^\d{4}-\d{2}-\d{2}$")
            .When(x => x.LastReceivedBefore is not null);
        RuleFor(x => x.SortBy).MaximumLength(40);
        RuleFor(x => x.SortDirection).Must(value =>
            value is null || value.Equals("asc", StringComparison.OrdinalIgnoreCase)
            || value.Equals("desc", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record InventoryLedgerExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IInventoryLedgerExportWriter
{
    byte[] Write(
        string title,
        string selection,
        IReadOnlyList<(InventoryLedgerRowDto Parent, IReadOnlyList<InventoryLedgerLineDto> Lines)> rows);
}

public sealed class ExportInventoryLedgerHandler(
    IInventoryLedgerStore store,
    IInventoryLedgerExportWriter writer)
    : IRequestHandler<ExportInventoryLedgerQuery, InventoryLedgerExportResult>
{
    /// <summary>A PDF with every movement for a whole warehouse is unusable.</summary>
    public const int MaxExportSkus = 500;

    public async Task<InventoryLedgerExportResult> Handle(
        ExportInventoryLedgerQuery request, CancellationToken cancellationToken)
    {
        var rows = await store.QueryWithLinesAsync(
            request.Department, request.Class, request.Category,
            request.ExcludeZero, request.LastReceivedBefore,
            request.SortBy, request.SortDirection, MaxExportSkus + 1, cancellationToken);
        if (rows.Count > MaxExportSkus)
        {
            throw new ValidationFailedException(new[]
            {
                new ValidationFieldError("Selection", "too-many-skus",
                    $"Narrow the selection; the PDF export is limited to {MaxExportSkus} SKUs."),
            });
        }

        var names = await store.GetSelectionNamesAsync(
            request.Department, request.Class, request.Category, cancellationToken);
        var selection = LedgerSelection.Describe(
            names.DepartmentName, names.ClassName, names.CategoryName,
            request.ExcludeZero, request.LastReceivedBefore);
        var content = writer.Write("Inventory Ledger", selection, rows);
        return new InventoryLedgerExportResult(
            ExportInventoryLedgerQuery.FileName,
            ExportInventoryLedgerQuery.ContentType,
            content);
    }
}

/// <summary>Shared human-readable description of the ledger selection filters.</summary>
public static class LedgerSelection
{
    public static string Describe(
        string? departmentName, string? className, string? categoryName,
        bool excludeZero, string? lastReceivedBefore)
    {
        var parts = new List<string>
        {
            $"Department like '{departmentName ?? "*"}'",
            $"Class like '{className ?? "*"}'",
            $"Category like '{categoryName ?? "*"}'",
        };
        if (excludeZero) parts.Add("Excluding items with zero balance");
        if (!string.IsNullOrWhiteSpace(lastReceivedBefore))
        {
            parts.Add($"Last Received Date <= {lastReceivedBefore}");
        }

        if (parts.Count == 1) return parts[0];
        return string.Join(", ", parts.Take(parts.Count - 1))
            + ", and " + parts[^1];
    }
}

/// <summary>Excel workbook: one worksheet per SKU with its stock ledger.</summary>
public sealed record ExportInventoryLedgerExcelQuery(
    string? Department = null,
    string? Class = null,
    string? Category = null,
    bool ExcludeZero = false,
    string? LastReceivedBefore = null,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<InventoryLedgerExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Inventory Ledger.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class ExportInventoryLedgerExcelQueryValidator
    : AbstractValidator<ExportInventoryLedgerExcelQuery>
{
    public ExportInventoryLedgerExcelQueryValidator()
    {
        RuleFor(x => x.Department).MaximumLength(2);
        RuleFor(x => x.Class).MaximumLength(2);
        RuleFor(x => x.Category).MaximumLength(2);
        RuleFor(x => x.LastReceivedBefore).Matches(@"^\d{4}-\d{2}-\d{2}$")
            .When(x => x.LastReceivedBefore is not null);
        RuleFor(x => x.SortBy).MaximumLength(40);
        RuleFor(x => x.SortDirection).Must(value =>
            value is null || value.Equals("asc", StringComparison.OrdinalIgnoreCase)
            || value.Equals("desc", StringComparison.OrdinalIgnoreCase));
    }
}

public interface IInventoryLedgerExcelExportWriter
{
    byte[] Write(
        string title,
        string selection,
        IReadOnlyList<(InventoryLedgerRowDto Parent, IReadOnlyList<InventoryLedgerLineDto> Lines)> rows);
}

public sealed class ExportInventoryLedgerExcelHandler(
    IInventoryLedgerStore store,
    IInventoryLedgerExcelExportWriter writer)
    : IRequestHandler<ExportInventoryLedgerExcelQuery, InventoryLedgerExportResult>
{
    public async Task<InventoryLedgerExportResult> Handle(
        ExportInventoryLedgerExcelQuery request, CancellationToken cancellationToken)
    {
        var rows = await store.QueryWithLinesAsync(
            request.Department, request.Class, request.Category,
            request.ExcludeZero, request.LastReceivedBefore,
            request.SortBy, request.SortDirection,
            ExportInventoryLedgerHandler.MaxExportSkus + 1, cancellationToken);
        if (rows.Count > ExportInventoryLedgerHandler.MaxExportSkus)
        {
            throw new ValidationFailedException(new[]
            {
                new ValidationFieldError("Selection", "too-many-skus",
                    $"Narrow the selection; the export is limited to {ExportInventoryLedgerHandler.MaxExportSkus} SKUs."),
            });
        }

        var names = await store.GetSelectionNamesAsync(
            request.Department, request.Class, request.Category, cancellationToken);
        var selection = LedgerSelection.Describe(
            names.DepartmentName, names.ClassName, names.CategoryName,
            request.ExcludeZero, request.LastReceivedBefore);
        var content = writer.Write("Inventory Ledger", selection, rows);
        return new InventoryLedgerExportResult(
            ExportInventoryLedgerExcelQuery.FileName,
            ExportInventoryLedgerExcelQuery.ContentType,
            content);
    }
}
