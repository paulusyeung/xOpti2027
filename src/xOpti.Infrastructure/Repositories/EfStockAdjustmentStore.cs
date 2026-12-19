using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Domain.Values;
using xOpti.Infrastructure.Identity;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfStockAdjustmentStore(XOptiDbContext context) : IStockAdjustmentStore
{
    public async Task<StockAdjustmentReport?> GetAsync(
        string txNumber, CancellationToken cancellationToken)
    {
        var header = await context.TxHeaders.AsNoTracking()
            .SingleOrDefaultAsync(row => row.TxNumber == txNumber, cancellationToken);
        if (header is null) return null;

        var staffCode = await context.TxSalePersons.AsNoTracking()
            .Where(row => row.TxNumber == txNumber)
            .Select(row => row.StaffCode)
            .FirstOrDefaultAsync(cancellationToken);

        var details = await context.TxDetails.AsNoTracking()
            .Where(row => row.TxNumber == txNumber)
            .OrderBy(row => row.RowNo)
            .ToListAsync(cancellationToken);
        var skus = details.Select(row => row.Sku).Distinct().ToList();
        var descriptions = await
            (from detail in context.TxDetails.AsNoTracking()
             join inventory in context.InventoryItems.AsNoTracking()
                 on detail.Sku equals inventory.Sku into stock
             from inventory in stock.DefaultIfEmpty()
             join category in context.Categories.AsNoTracking()
                 on new { inventory.DepartmentCode, inventory.ClassCode, inventory.CategoryCode }
                 equals new { category.DepartmentCode, category.ClassCode, category.CategoryCode }
                 into categories
             from category in categories.DefaultIfEmpty()
             join brand in context.Brands.AsNoTracking()
                 on inventory.BrandCode equals brand.BrandCode into brands
             from brand in brands.DefaultIfEmpty()
             where skus.Contains(detail.Sku)
             select new
             {
                 detail.Sku,
                 Description = (category == null ? string.Empty : category.CategoryName + " - ")
                     + detail.Sku
                     + (brand == null ? string.Empty : "/" + brand.BrandDescription),
             })
            .Distinct()
            .ToDictionaryAsync(row => row.Sku, row => row.Description, cancellationToken);

        var lines = details.Select(row => new StockAdjustmentLine(
            descriptions.GetValueOrDefault(row.Sku) ?? row.Sku,
            row.Qty,
            row.UnitCost.Amount * row.Qty)).ToList();

        return new StockAdjustmentReport(
            header.TxNumber,
            header.DateOfEntry,
            header.RefNumber,
            header.Particulars,
            staffCode,
            lines,
            TxStatus.Describe("SJ", header.Status));
    }
}
