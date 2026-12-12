using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Stock Rejected Journal: RJ transactions selected by header date
/// (frmAskDateRange), with per-detail GST/PST/Gross amounts from the
/// Crystal BulidData formula, grouped by detail date.
/// </summary>
public sealed class EfStockRejectedListingStore(XOptiDbContext context)
    : IStockRejectedListingStore
{
    private const string DetailSql = """
        SELECT h.tx_number AS "reject_number",
               h.ref_number AS "purchase_number",
               COALESCE(sup.supplier_name, h.supplier_code) AS "supplier_name",
               d.date_of_entry AS "date",
               sp.staff_code AS "staff_code",
               i.sku AS "sku",
               cat.category_name AS "category_name",
               COALESCE(b.brand_description, i.brand_code) AS "brand_name",
               d.qty::numeric AS "quantity",
               d.unit_cost AS "unit_cost",
               d.amount AS "amount",
               d.tax_code AS "tax_code"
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
        WHERE h.tx_type = 'RJ'
          AND h.date_of_entry >= {0} AND h.date_of_entry < {1}
        ORDER BY d.date_of_entry, h.tx_number, i.sku
        """;

    public async Task<StockRejectedListingDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken)
    {
        if (dateFrom > dateTo) (dateFrom, dateTo) = (dateTo, dateFrom);

        var details = await context.Database
            .SqlQueryRaw<DetailRow>(
                DetailSql,
                dateFrom,
                dateTo.AddDays(1))
            .ToListAsync(cancellationToken);

        var rows = new List<StockRejectedListingRowDto>();
        var sequence = 0;
        foreach (var group in details.GroupBy(row => row.Date.Date).OrderBy(group => group.Key))
        {
            var daily = new DailyTotals();
            foreach (var detail in group)
            {
                var taxes = Taxes(detail);
                daily.Add(detail, taxes);
                rows.Add(new StockRejectedListingRowDto(
                    "detail", Next(ref sequence),
                    detail.Date.ToString("yyyy-MM-dd"),
                    detail.RejectNumber,
                    detail.StaffCode,
                    detail.PurchaseNumber ?? string.Empty,
                    detail.SupplierName ?? string.Empty,
                    Particular(detail),
                    detail.Sku,
                    detail.Quantity,
                    detail.UnitCost,
                    detail.Amount,
                    taxes.Gst,
                    taxes.Pst,
                    taxes.Gross));
            }

            rows.Add(new StockRejectedListingRowDto(
                "daily", Next(ref sequence),
                group.Key.ToString("yyyy-MM-dd"),
                string.Empty, string.Empty, string.Empty, string.Empty,
                string.Empty, string.Empty,
                daily.Quantity, 0m,
                daily.Net, daily.Gst, daily.Pst, daily.Gross));
        }

        var totals = new DailyTotals();
        foreach (var detail in details) totals.Add(detail, Taxes(detail));

        rows.Add(new StockRejectedListingRowDto(
            "total", Next(ref sequence),
            string.Empty, "Grand Total",
            string.Empty, string.Empty, string.Empty,
            string.Empty, string.Empty,
            totals.Quantity, 0m,
            totals.Net, totals.Gst, totals.Pst, totals.Gross));

        return new StockRejectedListingDto(
            dateFrom, dateTo, rows,
            totals.Quantity, totals.Net, totals.Gst, totals.Pst, totals.Gross);
    }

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

    private static (decimal Gst, decimal Pst, decimal Gross) Taxes(DetailRow detail)
    {
        var amount = detail.Amount;
        var code = string.IsNullOrWhiteSpace(detail.TaxCode) ? null : detail.TaxCode.Trim();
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
        return (gst, pst, gross);
    }

    private sealed class DailyTotals
    {
        public decimal Quantity { get; private set; }
        public decimal Net { get; private set; }
        public decimal Gst { get; private set; }
        public decimal Pst { get; private set; }
        public decimal Gross { get; private set; }

        public void Add(DetailRow detail, (decimal Gst, decimal Pst, decimal Gross) taxes)
        {
            Quantity += detail.Quantity;
            Net += detail.Amount;
            Gst += taxes.Gst;
            Pst += taxes.Pst;
            Gross += taxes.Gross;
        }
    }

    private sealed class DetailRow
    {
        public string RejectNumber { get; set; } = string.Empty;
        public string? PurchaseNumber { get; set; }
        public string? SupplierName { get; set; }
        public DateTime Date { get; set; }
        public string StaffCode { get; set; } = string.Empty;
        public string Sku { get; set; } = string.Empty;
        public string? CategoryName { get; set; }
        public string? BrandName { get; set; }
        public decimal Quantity { get; set; }
        public decimal UnitCost { get; set; }
        public decimal Amount { get; set; }
        public string? TaxCode { get; set; }
    }
}
