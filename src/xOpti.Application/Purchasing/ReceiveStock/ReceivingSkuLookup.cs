using FluentValidation;
using xOpti.Application.Authorization;
using xOpti.Application.Common;
using xOpti.Application.Inventory.Catalogue;
using xOpti.Application.Inventory.Valuation;
using xOpti.Application.Pipeline;

namespace xOpti.Application.Purchasing.ReceiveStock;

/// <summary>
/// SKU information needed by the Stock Received screen: catalogue
/// descriptions and dimensions, pricing, and the average cost used as
/// the default unit cost. Exposed under the receiving permission so a
/// stock receiver does not need inventory-maintenance rights.
/// </summary>
public sealed record ReceivingSkuDto(
    string Sku,
    string? Name,
    string? DepartmentName,
    string? ClassName,
    string? CategoryName,
    string? SupplierCode,
    string? SupplierName,
    string? BrandCode,
    string? BrandDescription,
    string? MaterialCode,
    string? MaterialDescription,
    string? Model,
    string? Color,
    string? Size,
    double? Sphere,
    double? Cylinder,
    double? BaseCurve,
    int? Bridge,
    int? Temple,
    int QtyOnHand,
    decimal AverageCost,
    decimal RetailPrice,
    decimal LeastSellingPrice,
    bool LotTracked);

public sealed record ReceivingSkuSummaryDto(
    string Sku,
    string? Name,
    string? BrandDescription,
    string? CategoryName);

public sealed record GetReceivingSkuQuery(string Sku)
    : IQuery<ReceivingSkuDto>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryReceive };
}

public sealed class GetReceivingSkuQueryValidator : AbstractValidator<GetReceivingSkuQuery>
{
    public GetReceivingSkuQueryValidator() => RuleFor(x => x.Sku).NotEmpty().MaximumLength(13);
}

public sealed class GetReceivingSkuHandler(ICatalogueStore catalogue, IValuationStore valuation)
    : IRequestHandler<GetReceivingSkuQuery, ReceivingSkuDto>
{
    public async Task<ReceivingSkuDto> Handle(GetReceivingSkuQuery request, CancellationToken ct)
    {
        var item = await catalogue.FindAsync(request.Sku, ct)
            ?? throw new ValidationFailedException(new[]
            {
                new ValidationFieldError("Sku", "not-found", $"SKU '{request.Sku}' was not found."),
            });
        var prices = await catalogue.GetPricesAsync(request.Sku, ct);
        var valuationRow = await valuation.GetAsync(request.Sku, ct);

        return new ReceivingSkuDto(
            item.Sku, item.Name, item.DepartmentName, item.ClassName, item.CategoryName,
            item.SupplierCode, item.SupplierName, item.BrandCode, item.BrandDescription,
            item.MaterialCode, item.MaterialDescription, item.Model, item.Color, item.Size,
            item.Sphere, item.Cylinder, item.BaseCurve,
            item.Bridge, item.Temple,
            valuationRow?.QtyOnHand ?? item.QtyOnHand,
            valuationRow?.AverageCost?.Amount ?? 0,
            prices.RetailPrice ?? 0,
            prices.LeastSellingPrice ?? 0,
            item.LotTracked);
    }
}

public sealed record SearchReceivingSkusQuery(string? Search, int PageSize)
    : IQuery<IReadOnlyList<ReceivingSkuSummaryDto>>, IHasPermissions
{
    public IReadOnlyList<string> RequiredPermissions => new[] { PermissionNames.InventoryReceive };
}

public sealed class SearchReceivingSkusHandler(ICatalogueStore catalogue)
    : IRequestHandler<SearchReceivingSkusQuery, IReadOnlyList<ReceivingSkuSummaryDto>>
{
    public async Task<IReadOnlyList<ReceivingSkuSummaryDto>> Handle(
        SearchReceivingSkusQuery request, CancellationToken ct)
    {
        var size = Math.Clamp(request.PageSize, 1, 50);
        var (rows, _, _) = await catalogue.PageAsync(
            request.Search, null, size, null, null, null, ct);
        return rows.Take(size)
            .Select(row => new ReceivingSkuSummaryDto(
                row.Sku, row.Name, row.BrandDescription, row.CategoryName))
            .ToList();
    }
}
