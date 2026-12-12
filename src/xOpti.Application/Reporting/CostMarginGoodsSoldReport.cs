using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

/// <summary>One row of the legacy Report &gt; Sales &gt; Cost and Margin of Goods Sold.</summary>
public sealed record CostMarginRowDto(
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
    decimal Quantity,
    decimal SalesAmount,
    decimal TotalCost,
    decimal GrossMargin,
    decimal PercentInTotalSales);

public sealed record CostMarginPageDto(
    IReadOnlyList<CostMarginRowDto> Items,
    int TotalCount,
    decimal TotalQuantity,
    decimal TotalSalesAmount,
    decimal TotalCost,
    decimal TotalGrossMargin);

public sealed record CostMarginSelectionNamesDto(
    string? DepartmentName, string? ClassName, string? CategoryName);

public interface ICostMarginReportStore
{
    Task<CostMarginPageDto> QueryAsync(
        string? department, string? classCode, string? category,
        int page, int pageSize, string? sortBy, string? sortDirection,
        CancellationToken cancellationToken);

    Task<CostMarginPageDto> QueryAllAsync(
        string? department, string? classCode, string? category,
        string? sortBy, string? sortDirection,
        CancellationToken cancellationToken);

    Task<InsufficientStockOptionsDto> GetOptionsAsync(CancellationToken cancellationToken);

    Task<CostMarginSelectionNamesDto> GetSelectionNamesAsync(
        string? department, string? classCode, string? category,
        CancellationToken cancellationToken);
}

public sealed record GetCostMarginQuery(
    string? Department = null,
    string? Class = null,
    string? Category = null,
    int Page = 1,
    int PageSize = 50,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<CostMarginPageDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.CostView };
}

public sealed class GetCostMarginQueryValidator : AbstractValidator<GetCostMarginQuery>
{
    public GetCostMarginQueryValidator()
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

public sealed class GetCostMarginHandler(ICostMarginReportStore store)
    : IRequestHandler<GetCostMarginQuery, CostMarginPageDto>
{
    public Task<CostMarginPageDto> Handle(
        GetCostMarginQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(
            request.Department, request.Class, request.Category,
            request.Page, request.PageSize, request.SortBy, request.SortDirection,
            cancellationToken);
}

public sealed record GetCostMarginOptionsQuery
    : IQuery<InsufficientStockOptionsDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.CostView };
}

public sealed class GetCostMarginOptionsHandler(ICostMarginReportStore store)
    : IRequestHandler<GetCostMarginOptionsQuery, InsufficientStockOptionsDto>
{
    public Task<InsufficientStockOptionsDto> Handle(
        GetCostMarginOptionsQuery request, CancellationToken cancellationToken) =>
        store.GetOptionsAsync(cancellationToken);
}

public sealed record ExportCostMarginQuery(
    string? Department = null,
    string? Class = null,
    string? Category = null,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<CostMarginExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Cost and Margin of Goods Sold.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.CostView };
}

public sealed class ExportCostMarginQueryValidator : AbstractValidator<ExportCostMarginQuery>
{
    public ExportCostMarginQueryValidator()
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

public sealed record CostMarginExportResult(
    string FileName, string ContentType, byte[] Content);

public interface ICostMarginExportWriter
{
    byte[] Write(string title, string selection, CostMarginPageDto report);
}

public sealed class ExportCostMarginHandler(
    ICostMarginReportStore store,
    ICostMarginExportWriter writer)
    : IRequestHandler<ExportCostMarginQuery, CostMarginExportResult>
{
    public async Task<CostMarginExportResult> Handle(
        ExportCostMarginQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAllAsync(
            request.Department, request.Class, request.Category,
            request.SortBy, request.SortDirection, cancellationToken);
        var names = await store.GetSelectionNamesAsync(
            request.Department, request.Class, request.Category, cancellationToken);
        var selection = "Department Code like '" + (request.Department?.Trim() ?? "*")
            + "' and Class Code like '" + (request.Class?.Trim() ?? "*")
            + "' and Category Code like '" + (request.Category?.Trim() ?? "*") + "'";
        _ = names;
        var content = writer.Write("Cost and Margin of Goods Sold", selection, report);
        return new CostMarginExportResult(
            ExportCostMarginQuery.FileName, ExportCostMarginQuery.ContentType, content);
    }
}
