using Microsoft.EntityFrameworkCore;
using xOpti.Domain.Values;
using xOpti.Infrastructure.Persistence;
using xOpti.Infrastructure.Persistence.Entities;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Legacy OLTP_IC summary posting. Mirrors AppOLTP.bas: for each stock
/// movement it updates supplier_summary, invt_summary and category_summary
/// alongside the inventory/lot rows. All tables are pre-aggregated legacy
/// tables (ExcludeFromMigrations) that xOpti keeps in sync for parity.
/// </summary>
internal static class StockSummaryPosting
{
    public static async Task ApplyAsync(
        XOptiDbContext context,
        TransactionType type,
        string? supplierCode,
        DateOnly businessDate,
        IReadOnlyList<SummaryLine> lines,
        CancellationToken ct)
    {
        var year = businessDate.Year;
        var month = businessDate.Month;
        var first = new DateTime(year, month, 1);

        // RJ rows store negative qty/amount; the legacy summary adds those
        // signed values to its rejected columns.
        var totalQty = lines.Sum(line => line.Qty);
        var totalAmount = decimal.Round(lines.Sum(line => line.Amount), 4);

        if (!string.IsNullOrWhiteSpace(supplierCode))
        {
            var supplier = await context.SupplierSummaries.FindAsync(
                new object[] { supplierCode, year, month, first }, ct);
            if (supplier is null)
            {
                supplier = new SupplierSummary
                {
                    SupplierCode = supplierCode,
                    Year = year,
                    Month = month,
                    FirstDateOfMonth = first,
                };
                context.SupplierSummaries.Add(supplier);
            }

            if (type == TransactionType.StockReceived)
            {
                supplier.QtyPurchased = (supplier.QtyPurchased ?? 0) + totalQty;
                supplier.AmountPurchased = decimal.Round(
                    (supplier.AmountPurchased ?? 0) + totalAmount, 4);
            }
            else if (type == TransactionType.StockRejected)
            {
                supplier.QtyRejected = (supplier.QtyRejected ?? 0) + totalQty;
                supplier.AmountRejected = decimal.Round(
                    (supplier.AmountRejected ?? 0) + totalAmount, 4);
            }
        }

        var skus = lines.Select(line => line.Sku).Distinct().ToList();
        var inventoryRows = await context.InventoryItems.AsNoTracking()
            .Where(row => skus.Contains(row.Sku))
            .ToDictionaryAsync(row => row.Sku, ct);
        var categoryByKey = await context.Categories.AsNoTracking()
            .ToDictionaryAsync(row =>
                (row.DepartmentCode, row.ClassCode, row.CategoryCode), ct);

        foreach (var line in lines)
        {
            var inv = await context.InvtSummaries.FindAsync(
                new object[] { line.Sku, year, month, first }, ct);
            if (inv is null)
            {
                inv = new InvtSummaryRow
                {
                    Sku = line.Sku,
                    Year = year,
                    Month = month,
                    FirstDateOfMonth = first,
                };
                context.InvtSummaries.Add(inv);
            }

            inv.QtyCd = (inv.QtyCd ?? 0) + line.Qty;
            inv.AmountCd = decimal.Round((inv.AmountCd ?? 0) + line.Amount, 4);
            if (type == TransactionType.StockRejected)
            {
                inv.QtyRejected = (inv.QtyRejected ?? 0) + line.Qty;
                inv.AmountRejected = decimal.Round(
                    (inv.AmountRejected ?? 0) + line.Amount, 4);
            }
            else if (type == TransactionType.StockAdjustment)
            {
                if (line.Qty >= 0)
                {
                    inv.QtyAdjustedIncr = (inv.QtyAdjustedIncr ?? 0) + line.Qty;
                    inv.AmountAdjustedIncr = decimal.Round(
                        (inv.AmountAdjustedIncr ?? 0) + line.Amount, 4);
                }
                else
                {
                    inv.QtyAdjustedDecr = (inv.QtyAdjustedDecr ?? 0) + line.Qty;
                    inv.AmountAdjustedDecr = decimal.Round(
                        (inv.AmountAdjustedDecr ?? 0) + line.Amount, 4);
                }
            }

            // Category summary is keyed by the SKU's category path.
            if (!inventoryRows.TryGetValue(line.Sku, out var inventory)
                || !categoryByKey.TryGetValue(
                    (inventory.DepartmentCode, inventory.ClassCode, inventory.CategoryCode),
                    out var category))
            {
                continue;
            }

            var cat = await context.CategorySummaries.FindAsync(
                new object[] { category.DepartmentCode, category.ClassCode,
                    category.CategoryCode, year, month, first }, ct);
            if (cat is null)
            {
                cat = new CategorySummaryRow
                {
                    DepartmentCode = category.DepartmentCode,
                    ClassCode = category.ClassCode,
                    CategoryCode = category.CategoryCode,
                    Year = year,
                    Month = month,
                    FirstDateOfMonth = first,
                };
                context.CategorySummaries.Add(cat);
            }

            cat.QtyCd = (cat.QtyCd ?? 0) + line.Qty;
            cat.AmountCd = decimal.Round((cat.AmountCd ?? 0) + line.Amount, 4);
            if (type == TransactionType.StockRejected)
            {
                cat.QtyRejected = (cat.QtyRejected ?? 0) + line.Qty;
                cat.AmountRejected = decimal.Round(
                    (cat.AmountRejected ?? 0) + line.Amount, 4);
            }
            else if (type == TransactionType.StockAdjustment)
            {
                if (line.Qty >= 0)
                {
                    cat.QtyAdjustedIncr = (cat.QtyAdjustedIncr ?? 0) + line.Qty;
                    cat.AmountAdjustedIncr = decimal.Round(
                        (cat.AmountAdjustedIncr ?? 0) + line.Amount, 4);
                }
                else
                {
                    cat.QtyAdjustedDecr = (cat.QtyAdjustedDecr ?? 0) + line.Qty;
                    cat.AmountAdjustedDecr = decimal.Round(
                        (cat.AmountAdjustedDecr ?? 0) + line.Amount, 4);
                }
            }
        }
    }

    public sealed record SummaryLine(
        string Sku, int Qty, decimal Amount);
}
