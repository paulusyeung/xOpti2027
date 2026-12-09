using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

/// <summary>One row of the legacy Report &gt; Inventory &gt; Inventory Listing (Short).</summary>
public sealed record InventoryShortRowDto(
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
    double? Diameter,
    double? Sphere,
    double? Cylinder,
    double? BaseCurve,
    string? LastReceived,
    int QtyOnHand,
    decimal UnitCost,
    decimal TotalCost);

public sealed record InventoryShortPageDto(
    IReadOnlyList<InventoryShortRowDto> Items,
    int TotalCount);

public interface IInventoryShortReportStore
{
    Task<InventoryShortPageDto> QueryAsync(
        string? department, string? classCode, string? category,
        bool excludeZero, string? lastReceivedBefore,
        int page, int pageSize, string? sortBy, string? sortDirection,
        CancellationToken cancellationToken);

    Task<InventoryShortSelectionNamesDto> GetSelectionNamesAsync(
        string? department, string? classCode, string? category,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<InventoryShortRowDto>> QueryAllAsync(
        string? department, string? classCode, string? category,
        bool excludeZero, string? lastReceivedBefore,
        string? sortBy, string? sortDirection,
        CancellationToken cancellationToken);
}

public sealed record InventoryShortSelectionNamesDto(
    string? DepartmentName, string? ClassName, string? CategoryName);

public sealed record GetInventoryShortQuery(
    string? Department = null,
    string? Class = null,
    string? Category = null,
    bool ExcludeZero = false,
    string? LastReceivedBefore = null,
    int Page = 1,
    int PageSize = 50,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<InventoryShortPageDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetInventoryShortQueryValidator : AbstractValidator<GetInventoryShortQuery>
{
    public GetInventoryShortQueryValidator()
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

public sealed class GetInventoryShortHandler(IInventoryShortReportStore store)
    : IRequestHandler<GetInventoryShortQuery, InventoryShortPageDto>
{
    public Task<InventoryShortPageDto> Handle(
        GetInventoryShortQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(
            request.Department, request.Class, request.Category,
            request.ExcludeZero, request.LastReceivedBefore,
            request.Page, request.PageSize, request.SortBy, request.SortDirection,
            cancellationToken);
}

public sealed record ExportInventoryShortQuery(
    string? Department = null,
    string? Class = null,
    string? Category = null,
    bool ExcludeZero = false,
    string? LastReceivedBefore = null,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<InventoryShortExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Inventory Listing (Short).xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class ExportInventoryShortQueryValidator : AbstractValidator<ExportInventoryShortQuery>
{
    public ExportInventoryShortQueryValidator()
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

public sealed record InventoryShortExportResult(
    string FileName, string ContentType, byte[] Content);

public interface IInventoryShortExportWriter
{
    byte[] Write(string title, string selection, IReadOnlyList<InventoryShortRowDto> rows);
}

public sealed class ExportInventoryShortHandler(
    IInventoryShortReportStore store,
    IInventoryShortExportWriter writer)
    : IRequestHandler<ExportInventoryShortQuery, InventoryShortExportResult>
{
    public async Task<InventoryShortExportResult> Handle(
        ExportInventoryShortQuery request, CancellationToken cancellationToken)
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
        var content = writer.Write("Inventory Listing (Short)", selection, rows);
        return new InventoryShortExportResult(
            ExportInventoryShortQuery.FileName, ExportInventoryShortQuery.ContentType, content);
    }
}
