using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;
using xOpti.Application.Ports;

namespace xOpti.Application.Reporting;

/// <summary>
/// One row of the legacy Report &gt; Inventory &gt; Insufficient Stock
/// Listing. The SKU is the row identity because the legacy report lists every
/// inventory record whose on-order quantity exceeds what is on hand.
/// </summary>
public sealed record InsufficientStockRowDto(
    string Sku,
    string? DepartmentCode,
    string? DepartmentName,
    string? ClassCode,
    string? ClassName,
    string? CategoryCode,
    string? CategoryName,
    string? BrandCode,
    string? Model,
    string? SupplierCode,
    string? SupplierName,
    string? Color,
    string? Size,
    string? MaterialCode,
    string? MaterialDescription,
    double? Diameter,
    double? Sphere,
    double? Cylinder,
    double? BaseCurve,
    int QtyOnHand,
    int QtySaleOrder,
    int Insufficient);

public sealed record InsufficientStockPageDto(
    IReadOnlyList<InsufficientStockRowDto> Items,
    int TotalCount);

public sealed record InventoryReportOptionDto(string Code, string Name, string? Parent);

public sealed record InsufficientStockOptionsDto(
    IReadOnlyList<InventoryReportOptionDto> Departments,
    IReadOnlyList<InventoryReportOptionDto> Classes,
    IReadOnlyList<InventoryReportOptionDto> Categories);

public interface IInsufficientStockReportStore
{
    Task<InsufficientStockPageDto> QueryAsync(
        string? department,
        string? classCode,
        string? category,
        int page,
        int pageSize,
        string? sortBy,
        string? sortDirection,
        CancellationToken cancellationToken);

    Task<InsufficientStockOptionsDto> GetOptionsAsync(CancellationToken cancellationToken);
}

public sealed record GetInsufficientStockReportQuery(
    string? Department = null,
    string? Class = null,
    string? Category = null,
    int Page = 1,
    int PageSize = 50,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<InsufficientStockPageDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetInsufficientStockReportQueryValidator
    : AbstractValidator<GetInsufficientStockReportQuery>
{
    public GetInsufficientStockReportQueryValidator()
    {
        RuleFor(x => x.Department).MaximumLength(2);
        RuleFor(x => x.Class).MaximumLength(2);
        RuleFor(x => x.Category).MaximumLength(2);
        RuleFor(x => x.Page).GreaterThan(0);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
        RuleFor(x => x.SortBy).MaximumLength(40);
        RuleFor(x => x.SortDirection).Must(value =>
            value is null || value.Equals("asc", StringComparison.OrdinalIgnoreCase)
            || value.Equals("desc", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class GetInsufficientStockReportHandler(IInsufficientStockReportStore store)
    : IRequestHandler<GetInsufficientStockReportQuery, InsufficientStockPageDto>
{
    public Task<InsufficientStockPageDto> Handle(
        GetInsufficientStockReportQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(
            request.Department, request.Class, request.Category,
            request.Page, request.PageSize, request.SortBy, request.SortDirection,
            cancellationToken);
}

public sealed record GetInsufficientStockOptionsQuery
    : IQuery<InsufficientStockOptionsDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetInsufficientStockOptionsHandler(IInsufficientStockReportStore store)
    : IRequestHandler<GetInsufficientStockOptionsQuery, InsufficientStockOptionsDto>
{
    public Task<InsufficientStockOptionsDto> Handle(
        GetInsufficientStockOptionsQuery request, CancellationToken cancellationToken) =>
        store.GetOptionsAsync(cancellationToken);
}

public sealed record InsufficientStockExportResult(
    string FileName, string ContentType, byte[] Content);

public sealed record ExportInsufficientStockReportQuery(
    string? Department = null,
    string? Class = null,
    string? Category = null,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<InsufficientStockExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class ExportInsufficientStockReportQueryValidator
    : AbstractValidator<ExportInsufficientStockReportQuery>
{
    public ExportInsufficientStockReportQueryValidator()
    {
        RuleFor(x => x.Department).MaximumLength(2);
        RuleFor(x => x.Class).MaximumLength(2);
        RuleFor(x => x.Category).MaximumLength(2);
        RuleFor(x => x.SortBy).MaximumLength(40);
        RuleFor(x => x.SortDirection).Must(value =>
            value is null || value.Equals("asc", StringComparison.OrdinalIgnoreCase)
            || value.Equals("desc", StringComparison.OrdinalIgnoreCase));
    }
}

public enum InsufficientStockExportFormat
{
    Text,
    Number,
}

public sealed record InsufficientStockExportColumn(
    string Header,
    Func<InsufficientStockRowDto, object?> Value,
    InsufficientStockExportFormat Format = InsufficientStockExportFormat.Text);

public interface IInsufficientStockReportExportWriter
{
    byte[] Write(
        IReadOnlyList<InsufficientStockExportColumn> columns,
        IReadOnlyList<InsufficientStockRowDto> rows);
}

public sealed class ExportInsufficientStockReportHandler(
    IInsufficientStockReportStore store,
    IInsufficientStockReportExportWriter writer)
    : IRequestHandler<ExportInsufficientStockReportQuery, InsufficientStockExportResult>
{
    public async Task<InsufficientStockExportResult> Handle(
        ExportInsufficientStockReportQuery request, CancellationToken cancellationToken)
    {
        // Export the whole filtered result, not just the grid's current page.
        var page = await store.QueryAsync(
            request.Department, request.Class, request.Category,
            page: 1, pageSize: int.MaxValue,
            request.SortBy, request.SortDirection, cancellationToken);
        var content = writer.Write(InsufficientStockColumns.All, page.Items);
        return new InsufficientStockExportResult(
            "Insufficient Stock Listing.xlsx",
            ExportInsufficientStockReportQuery.ContentType,
            content);
    }
}

/// <summary>
/// Columns in the legacy Crystal order, with SKU No. moved first so the grid
/// can use it as the link into the SKU info dialog.
/// </summary>
public static class InsufficientStockColumns
{
    public static readonly IReadOnlyList<InsufficientStockExportColumn> All =
    [
        new("SKU No.", row => row.Sku),
        new("Department", row => row.DepartmentName ?? row.DepartmentCode),
        new("Class", row => row.ClassName ?? row.ClassCode),
        new("Category", row => row.CategoryName ?? row.CategoryCode),
        new("Brand", row => row.BrandCode),
        new("Model", row => row.Model),
        new("Supplier", row => row.SupplierName ?? row.SupplierCode),
        new("Color", row => row.Color),
        new("Size", row => row.Size),
        new("Material", row => row.MaterialDescription ?? row.MaterialCode),
        new("Diameter", row => row.Diameter, InsufficientStockExportFormat.Number),
        new("Sp.", row => row.Sphere, InsufficientStockExportFormat.Number),
        new("Cy.", row => row.Cylinder, InsufficientStockExportFormat.Number),
        new("B.C.", row => row.BaseCurve, InsufficientStockExportFormat.Number),
        new("On Hand", row => row.QtyOnHand, InsufficientStockExportFormat.Number),
        new("On Order", row => row.QtySaleOrder, InsufficientStockExportFormat.Number),
        new("Insufficient", row => row.Insufficient, InsufficientStockExportFormat.Number),
    ];
}
