using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Domain.Values;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfStockRejectedStore(XOptiDbContext context) : IStockRejectedStore
{
    public async Task<StockRejectedReport?> GetAsync(
        string txNumber, CancellationToken cancellationToken)
    {
        var header = await context.TxHeaders.AsNoTracking()
            .SingleOrDefaultAsync(row => row.TxNumber == txNumber, cancellationToken);
        if (header is null) return null;

        var staffCode = await context.TxSalePersons.AsNoTracking()
            .Where(row => row.TxNumber == txNumber)
            .Select(row => row.StaffCode)
            .FirstOrDefaultAsync(cancellationToken);

        var supplierName = await context.Suppliers.AsNoTracking()
            .Where(row => row.SupplierCode == header.SupplierCode)
            .Select(row => row.SupplierName)
            .FirstOrDefaultAsync(cancellationToken);

        var details = await context.TxDetails.AsNoTracking()
            .Where(row => row.TxNumber == txNumber)
            .OrderBy(row => row.Sku)
            .ThenBy(row => row.RowNo)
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

        var lines = details.Select(row =>
        {
            var amount = row.Amount.Amount;
            var code = string.IsNullOrWhiteSpace(row.TaxCode) ? null : row.TaxCode.Trim();
            var gst = code switch
            {
                null => 0m,
                "B" or "G" => amount * 0.07m,
                "g" => amount / 1.07m * 0.07m,
                _ => 0m,
            };
            var pst = code switch
            {
                null => 0m,
                "B" or "P" => amount * 0.07m,
                "p" => gst * 0.07m,
                _ => 0m,
            };
            var gross = gst == 0m && pst == 0m ? amount : amount + gst + pst;
            return new StockRejectedLine(
                descriptions.GetValueOrDefault(row.Sku) ?? row.Sku,
                row.Qty,
                row.UnitCost.Amount,
                amount,
                gst,
                pst,
                gross);
        }).ToList();

        return new StockRejectedReport(
            header.TxNumber,
            header.DateOfEntry,
            staffCode,
            header.RefNumber,
            supplierName,
            lines,
            TxStatus.Describe("RJ", header.Status));
    }
}
