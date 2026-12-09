using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

/// <summary>One row of the legacy Report &gt; Inventory &gt; Inventory Listing (By LSP).</summary>
public sealed record InventoryLspRowDto(
    string Sku,
    string? DepartmentName,
    string? ClassName,
    string? CategoryName,
    string? BrandCode,
    string? Model,
    string? SupplierName,
    string? Color,
    string? Size,
    string? MaterialDescription,
    string? LastReceived,
    int QtyOnHand,
    decimal UnitLsp,
    decimal TotalLsp);

public sealed record InventoryLspPageDto(
    IReadOnlyList<InventoryLspRowDto> Items,
    int TotalCount);

public interface IInventoryLspReportStore
{
    Task<InventoryLspPageDto> QueryAsync(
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

    Task<InventoryLspSelectionNamesDto> GetSelectionNamesAsync(
        string? department, string? classCode, string? category,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<InventoryLspRowDto>> QueryAllAsync(
        string? department,
        string? classCode,
        string? category,
        bool excludeZero,
        string? lastReceivedBefore,
        string? sortBy,
        string? sortDirection,
        CancellationToken cancellationToken);
}

public sealed record InventoryLspSelectionNamesDto(
    string? DepartmentName, string? ClassName, string? CategoryName);

public sealed record GetInventoryLspQuery(
    string? Department = null,
    string? Class = null,
    string? Category = null,
    bool ExcludeZero = false,
    string? LastReceivedBefore = null,
    int Page = 1,
    int PageSize = 50,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<InventoryLspPageDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetInventoryLspQueryValidator : AbstractValidator<GetInventoryLspQuery>
{
    public GetInventoryLspQueryValidator()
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

public sealed class GetInventoryLspHandler(IInventoryLspReportStore store)
    : IRequestHandler<GetInventoryLspQuery, InventoryLspPageDto>
{
    public Task<InventoryLspPageDto> Handle(
        GetInventoryLspQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(
            request.Department, request.Class, request.Category,
            request.ExcludeZero, request.LastReceivedBefore,
            request.Page, request.PageSize, request.SortBy, request.SortDirection,
            cancellationToken);
}

public sealed record ExportInventoryLspQuery(
    string? Department = null,
    string? Class = null,
    string? Category = null,
    bool ExcludeZero = false,
    string? LastReceivedBefore = null,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<InventoryLspExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Inventory Listing (By LSP).xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class ExportInventoryLspQueryValidator : AbstractValidator<ExportInventoryLspQuery>
{
    public ExportInventoryLspQueryValidator()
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

public sealed record InventoryLspExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IInventoryLspExportWriter
{
    byte[] Write(string title, string selection, IReadOnlyList<InventoryLspRowDto> rows);
}

public sealed class ExportInventoryLspHandler(
    IInventoryLspReportStore store,
    IInventoryLspExportWriter writer)
    : IRequestHandler<ExportInventoryLspQuery, InventoryLspExportResult>
{
    public async Task<InventoryLspExportResult> Handle(
        ExportInventoryLspQuery request, CancellationToken cancellationToken)
    {
        var rows = await store.QueryAllAsync(
            request.Department, request.Class, request.Category,
            request.ExcludeZero, request.LastReceivedBefore,
            request.SortBy, request.SortDirection, cancellationToken);
        var names = await store.GetSelectionNamesAsync(
            request.Department, request.Class, request.Category, cancellationToken);
        var selection = LedgerSelection.Describe(
            names.DepartmentName, names.ClassName, names.CategoryName,
            request.ExcludeZero, request.LastReceivedBefore);
        var content = writer.Write("Inventory Listing (By LSP)", selection, rows);
        return new InventoryLspExportResult(
            ExportInventoryLspQuery.FileName, ExportInventoryLspQuery.ContentType, content);
    }
}
