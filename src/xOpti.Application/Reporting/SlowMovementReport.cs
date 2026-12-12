using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Reporting;

/// <summary>One row of the legacy Report &gt; Inventory &gt; Slow Movement Inventory Listing.</summary>
public sealed record SlowMovementRowDto(
    string Sku,
    string? LastIssued,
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
    int QtyOnHand,
    decimal UnitCost,
    decimal TotalCost);

public sealed record SlowMovementPageDto(
    IReadOnlyList<SlowMovementRowDto> Items,
    int TotalCount,
    long Days,
    string CutoffDate,
    string CurrentDate);

public interface ISlowMovementReportStore
{
    Task<SlowMovementPageDto> QueryAsync(
        long days,
        int page, int pageSize, string? sortBy, string? sortDirection,
        CancellationToken cancellationToken);

    Task<SlowMovementPageDto> QueryAllAsync(
        long days,
        string? sortBy, string? sortDirection,
        CancellationToken cancellationToken);
}

public sealed record GetSlowMovementQuery(
    long Days = 30,
    int Page = 1,
    int PageSize = 50,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<SlowMovementPageDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class GetSlowMovementQueryValidator : AbstractValidator<GetSlowMovementQuery>
{
    public GetSlowMovementQueryValidator()
    {
        // The legacy 0-150 day restriction is intentionally not reproduced.
        RuleFor(x => x.Page).GreaterThan(0);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
        RuleFor(x => x.SortBy).MaximumLength(40);
        RuleFor(x => x.SortDirection).Must(value =>
            value is null || value.Equals("asc", StringComparison.OrdinalIgnoreCase)
            || value.Equals("desc", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class GetSlowMovementHandler(ISlowMovementReportStore store)
    : IRequestHandler<GetSlowMovementQuery, SlowMovementPageDto>
{
    public Task<SlowMovementPageDto> Handle(
        GetSlowMovementQuery request, CancellationToken cancellationToken) =>
        store.QueryAsync(
            request.Days, request.Page, request.PageSize,
            request.SortBy, request.SortDirection, cancellationToken);
}

public sealed record ExportSlowMovementQuery(
    long Days = 30,
    string? SortBy = null,
    string? SortDirection = null)
    : IQuery<SlowMovementExportResult>, IHasPermissions
{
    public const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string FileName = "Slow Movement Inventory Listing.xlsx";

    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryAdjust };
}

public sealed class ExportSlowMovementQueryValidator : AbstractValidator<ExportSlowMovementQuery>
{
    public ExportSlowMovementQueryValidator()
    {
        // The legacy 0-150 day restriction is intentionally not reproduced.
        RuleFor(x => x.SortBy).MaximumLength(40);
        RuleFor(x => x.SortDirection).Must(value =>
            value is null || value.Equals("asc", StringComparison.OrdinalIgnoreCase)
            || value.Equals("desc", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record SlowMovementExportResult(
    string FileName, string ContentType, byte[] Content);

public interface ISlowMovementExportWriter
{
    byte[] Write(SlowMovementPageDto report);
}

public sealed class ExportSlowMovementHandler(
    ISlowMovementReportStore store,
    ISlowMovementExportWriter writer)
    : IRequestHandler<ExportSlowMovementQuery, SlowMovementExportResult>
{
    public async Task<SlowMovementExportResult> Handle(
        ExportSlowMovementQuery request, CancellationToken cancellationToken)
    {
        var report = await store.QueryAllAsync(
            request.Days, request.SortBy, request.SortDirection, cancellationToken);
        var content = writer.Write(report);
        return new SlowMovementExportResult(
            ExportSlowMovementQuery.FileName,
            ExportSlowMovementQuery.ContentType,
            content);
    }
}
