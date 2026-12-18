using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Domain.Values;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

public sealed class EfStockReceivedStore(XOptiDbContext context) : IStockReceivedStore
{
    private sealed class FreightRow
    {
        public decimal OtherCharges { get; set; }
    }

    public async Task<StockReceivedReport?> GetAsync(
        string txNumber, CancellationToken cancellationToken)
    {
        var header = await context.TxHeaders.AsNoTracking()
            .SingleOrDefaultAsync(row => row.TxNumber == txNumber, cancellationToken);
        if (header is null) return null;

        var freightRow = await context.Database.SqlQueryRaw<FreightRow>(
                "SELECT other_charges FROM tx_header WHERE tx_number = {0}", txNumber)
            .SingleOrDefaultAsync(cancellationToken);
        var freight = freightRow?.OtherCharges ?? 0m;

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

        var lines = details.Select(row => new StockReceivedLine(
            descriptions.GetValueOrDefault(row.Sku) ?? row.Sku,
            row.Qty,
            row.UnitLsp.Amount,
            row.UnitCost.Amount)).ToList();

        return new StockReceivedReport(
            header.TxNumber,
            header.DateOfEntry,
            header.RefNumber,
            header.TrackingNumber,
            supplierName,
            staffCode,
            header.TotalCost.Amount,
            header.TaxA.Amount,
            freight,
            header.TotalAmount.Amount,
            lines,
            TxStatus.Describe("SR", header.Status));
    }
}
