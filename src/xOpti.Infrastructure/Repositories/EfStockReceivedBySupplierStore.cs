using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Stock Received (By Supplier): SR transactions selected by header date,
/// grouped by supplier, then detail date and transaction for the Detail tab;
/// one aggregate row per supplier for the Summary tab.
/// </summary>
public sealed class EfStockReceivedBySupplierStore(XOptiDbContext context)
    : IStockReceivedBySupplierStore
{
    private const string DetailSql = """
        SELECT h.tx_number AS "received_number",
               h.ref_number AS "invoice_number",
               h.tracking_number AS "purchase_number",
               COALESCE(sup.supplier_name, h.supplier_code) AS "supplier_name",
               h.total_cost AS "header_net_purchase",
               h.tax_a AS "all_tax",
               h.other_charges AS "freight",
               h.total_amount AS "gross_purchase",
               d.date_of_entry AS "date",
               sp.staff_code AS "staff_code",
               i.sku AS "sku",
               cat.category_name AS "category_name",
               COALESCE(b.brand_description, i.brand_code) AS "brand_name",
               d.qty::numeric AS "quantity",
               d.unit_lsp AS "unit_lsp",
               d.unit_cost AS "unit_cost",
               d.amount AS "amount"
        FROM public.tx_header AS h
        INNER JOIN public.tx_sale_person AS sp ON sp.tx_number = h.tx_number
        INNER JOIN public.tx_details AS d ON d.tx_number = h.tx_number
        INNER JOIN public.supplier AS sup ON sup.supplier_code = h.supplier_code
        INNER JOIN public.inventory AS i ON i.sku = d.sku
        INNER JOIN public.staff AS s ON s.staff_code = sp.staff_code
        INNER JOIN public.brand AS b ON b.brand_code = i.brand_code
        INNER JOIN public.category AS cat
          ON cat.department_code = i.department_code
         AND cat.class_code = i.class_code
         AND cat.category_code = i.category_code
        WHERE h.tx_type = 'SR'
          AND h.date_of_entry >= {0} AND h.date_of_entry < {1}
          AND ({2} = '' OR h.supplier_code = {2})
        ORDER BY COALESCE(sup.supplier_name, h.supplier_code), d.date_of_entry, h.tx_number, i.sku
        """;

    public async Task<StockReceivedBySupplierDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, string? supplierCode,
        CancellationToken cancellationToken)
    {
        if (dateFrom > dateTo) (dateFrom, dateTo) = (dateTo, dateFrom);
        var selectedSupplier = string.IsNullOrWhiteSpace(supplierCode) ? null : supplierCode.Trim();

        var details = await context.Database
            .SqlQueryRaw<DetailRow>(
                DetailSql,
                dateFrom,
                dateTo.AddDays(1),
                selectedSupplier ?? string.Empty)
            .ToListAsync(cancellationToken);

        var supplierName = selectedSupplier is null
            ? null
            : await context.Suppliers.AsNoTracking()
                .Where(row => row.SupplierCode == selectedSupplier)
                .Select(row => row.SupplierName)
                .FirstOrDefaultAsync(cancellationToken);

        var rows = new List<StockReceivedListingRowDto>();
        var summary = new List<StockReceivedBySupplierSummaryRowDto>();
        var detailSequence = 0;
        var summarySequence = 0;

        foreach (var supplier in details
                     .GroupBy(row => row.SupplierName ?? string.Empty)
                     .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
        {
            rows.Add(new StockReceivedListingRowDto(
                "supplier", Next(ref detailSequence),
                string.Empty, string.Empty, string.Empty, string.Empty, string.Empty,
                supplier.Key,
                string.Empty, string.Empty,
                0m, 0m, 0m, 0m, 0m, 0m, 0m));

            foreach (var day in supplier
                         .GroupBy(row => row.Date.Date)
                         .OrderBy(group => group.Key))
            {
                foreach (var transaction in day.GroupBy(row => (
                             row.ReceivedNumber, row.StaffCode, row.InvoiceNumber,
                             row.PurchaseNumber, row.SupplierName, row.HeaderNetPurchase,
                             row.AllTax, row.Freight, row.GrossPurchase)))
                {
                    var first = transaction.First();
                    rows.Add(new StockReceivedListingRowDto(
                        "header", Next(ref detailSequence),
                        string.Empty,
                        first.ReceivedNumber,
                        first.StaffCode,
                        first.InvoiceNumber ?? string.Empty,
                        first.PurchaseNumber ?? string.Empty,
                        first.SupplierName ?? string.Empty,
                        string.Empty, string.Empty,
                        0m, 0m, 0m,
                        first.HeaderNetPurchase,
                        first.AllTax,
                        first.Freight,
                        first.GrossPurchase));

                    foreach (var detail in transaction)
                    {
                        rows.Add(new StockReceivedListingRowDto(
                            "detail", Next(ref detailSequence),
                            detail.Date.ToString("yyyy-MM-dd"),
                            detail.ReceivedNumber,
                            detail.StaffCode,
                            detail.InvoiceNumber ?? string.Empty,
                            detail.PurchaseNumber ?? string.Empty,
                            detail.SupplierName ?? string.Empty,
                            Particular(detail),
                            detail.Sku,
                            detail.Quantity,
                            detail.UnitLsp,
                            detail.UnitCost,
                            detail.Amount,
                            0m, 0m, 0m));
                    }
                }

                var dayTransactions = DistinctTransactions(day);
                rows.Add(new StockReceivedListingRowDto(
                    "daily", Next(ref detailSequence),
                    day.Key.ToString("yyyy-MM-dd"),
                    string.Empty, string.Empty, string.Empty, string.Empty, supplier.Key,
                    string.Empty, string.Empty,
                    day.Sum(row => row.Quantity),
                    0m, 0m,
                    day.Sum(row => row.Amount),
                    dayTransactions.Sum(row => row.AllTax),
                    dayTransactions.Sum(row => row.Freight),
                    dayTransactions.Sum(row => row.GrossPurchase)));
            }

            var supplierTransactions = DistinctTransactions(supplier);
            var supplierQuantity = supplier.Sum(row => row.Quantity);
            var supplierNet = supplier.Sum(row => row.Amount);
            var supplierTax = supplierTransactions.Sum(row => row.AllTax);
            var supplierFreight = supplierTransactions.Sum(row => row.Freight);
            var supplierGross = supplierTransactions.Sum(row => row.GrossPurchase);

            rows.Add(new StockReceivedListingRowDto(
                "supplierTotal", Next(ref detailSequence),
                string.Empty, string.Empty, string.Empty, string.Empty, string.Empty,
                supplier.Key,
                string.Empty, string.Empty,
                supplierQuantity, 0m, 0m,
                supplierNet, supplierTax, supplierFreight, supplierGross));

            summary.Add(new StockReceivedBySupplierSummaryRowDto(
                Next(ref summarySequence),
                supplier.Key,
                supplierQuantity,
                supplierNet,
                supplierTax,
                supplierFreight,
                supplierGross));
        }

        var allTransactions = DistinctTransactions(details);
        var totalQuantity = details.Sum(row => row.Quantity);
        var totalNet = details.Sum(row => row.Amount);
        var totalTax = allTransactions.Sum(row => row.AllTax);
        var totalFreight = allTransactions.Sum(row => row.Freight);
        var totalGross = allTransactions.Sum(row => row.GrossPurchase);

        rows.Add(new StockReceivedListingRowDto(
            "total", Next(ref detailSequence),
            string.Empty, "Grand Total",
            string.Empty, string.Empty, string.Empty, supplierName ?? string.Empty,
            string.Empty, string.Empty,
            totalQuantity, 0m, 0m,
            totalNet, totalTax, totalFreight, totalGross));

        return new StockReceivedBySupplierDto(
            dateFrom, dateTo, selectedSupplier, supplierName,
            rows, summary,
            totalQuantity, totalNet, totalTax, totalFreight, totalGross);
    }

    private static List<DetailRow> DistinctTransactions(IEnumerable<DetailRow> details) =>
        details.GroupBy(row => row.ReceivedNumber)
            .Select(group => group.First())
            .ToList();

    private static string Next(ref int sequence) => (++sequence).ToString("D6");

    private static string Particular(DetailRow row)
    {
        var prefix = string.IsNullOrWhiteSpace(row.CategoryName)
            ? string.Empty
            : row.CategoryName + " - ";
        var brand = string.IsNullOrWhiteSpace(row.BrandName)
            ? string.Empty
            : "/" + row.BrandName;
        return prefix + row.Sku + brand;
    }

    private sealed class DetailRow
    {
        public string ReceivedNumber { get; set; } = string.Empty;
        public string? InvoiceNumber { get; set; }
        public string? PurchaseNumber { get; set; }
        public string? SupplierName { get; set; }
        public decimal HeaderNetPurchase { get; set; }
        public decimal AllTax { get; set; }
        public decimal Freight { get; set; }
        public decimal GrossPurchase { get; set; }
        public DateTime Date { get; set; }
        public string StaffCode { get; set; } = string.Empty;
        public string Sku { get; set; } = string.Empty;
        public string? CategoryName { get; set; }
        public string? BrandName { get; set; }
        public decimal Quantity { get; set; }
        public decimal UnitLsp { get; set; }
        public decimal UnitCost { get; set; }
        public decimal Amount { get; set; }
    }
}
