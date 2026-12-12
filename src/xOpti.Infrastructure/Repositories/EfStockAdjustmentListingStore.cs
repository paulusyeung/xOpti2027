using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Stock Adjustment listing: SJ transactions selected by header date
/// (frmAskDateRange), grouped by detail date.
/// </summary>
public sealed class EfStockAdjustmentListingStore(XOptiDbContext context)
    : IStockAdjustmentListingStore
{
    private const string DetailSql = """
        SELECT h.tx_number AS "adjustment_number",
               h.ref_number AS "reference_number",
               h.particulars AS "particulars",
               d.date_of_entry AS "date",
               sp.staff_code AS "staff_code",
               i.sku AS "sku",
               cat.category_name AS "category_name",
               COALESCE(b.brand_description, i.brand_code) AS "brand_name",
               d.qty::numeric AS "quantity",
               d.qty * d.unit_cost AS "amount"
        FROM public.tx_header AS h
        INNER JOIN public.tx_details AS d ON d.tx_number = h.tx_number
        INNER JOIN public.tx_sale_person AS sp ON sp.tx_number = h.tx_number
        INNER JOIN public.inventory AS i ON i.sku = d.sku
        INNER JOIN public.staff AS s ON s.staff_code = sp.staff_code
        INNER JOIN public.brand AS b ON b.brand_code = i.brand_code
        INNER JOIN public.category AS cat
          ON cat.department_code = i.department_code
         AND cat.class_code = i.class_code
         AND cat.category_code = i.category_code
        WHERE h.tx_type = 'SJ'
          AND h.date_of_entry >= {0} AND h.date_of_entry < {1}
        ORDER BY d.date_of_entry, h.tx_number, i.sku
        """;

    public async Task<StockAdjustmentListingDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken)
    {
        if (dateFrom > dateTo) (dateFrom, dateTo) = (dateTo, dateFrom);

        var details = await context.Database
            .SqlQueryRaw<DetailRow>(
                DetailSql,
                dateFrom,
                dateTo.AddDays(1))
            .ToListAsync(cancellationToken);

        var rows = new List<StockAdjustmentListingRowDto>();
        var sequence = 0;
        foreach (var group in details.GroupBy(row => row.Date.Date).OrderBy(group => group.Key))
        {
            foreach (var detail in group)
            {
                rows.Add(new StockAdjustmentListingRowDto(
                    "detail", Next(ref sequence),
                    detail.Sku,
                    detail.Date.ToString("yyyy-MM-dd"),
                    detail.AdjustmentNumber,
                    detail.ReferenceNumber ?? string.Empty,
                    detail.StaffCode,
                    detail.Particulars ?? string.Empty,
                    Particular(detail),
                    detail.Quantity,
                    detail.Amount));
            }

            rows.Add(new StockAdjustmentListingRowDto(
                "daily", Next(ref sequence),
                string.Empty,
                group.Key.ToString("yyyy-MM-dd"),
                string.Empty, string.Empty, string.Empty, string.Empty, string.Empty,
                group.Sum(row => row.Quantity),
                group.Sum(row => row.Amount)));
        }

        rows.Add(new StockAdjustmentListingRowDto(
            "total", Next(ref sequence),
            string.Empty, string.Empty, "Grand Total",
            string.Empty, string.Empty, string.Empty, string.Empty,
            details.Sum(row => row.Quantity),
            details.Sum(row => row.Amount)));

        return new StockAdjustmentListingDto(
            dateFrom, dateTo, rows,
            details.Sum(row => row.Quantity),
            details.Sum(row => row.Amount));
    }

    private static string Next(ref int sequence) => (++sequence).ToString("D6");

    private static string Particular(DetailRow row)
    {
        var category = string.IsNullOrWhiteSpace(row.CategoryName) ? null : row.CategoryName.Trim();
        var brand = string.IsNullOrWhiteSpace(row.BrandName) ? null : row.BrandName.Trim();
        return category is null && brand is null
            ? string.Empty
            : category is null ? brand!
            : brand is null ? category
            : category + " - " + brand;
    }

    private sealed class DetailRow
    {
        public string AdjustmentNumber { get; set; } = string.Empty;
        public string? ReferenceNumber { get; set; }
        public string? Particulars { get; set; }
        public DateTime Date { get; set; }
        public string StaffCode { get; set; } = string.Empty;
        public string Sku { get; set; } = string.Empty;
        public string? CategoryName { get; set; }
        public string? BrandName { get; set; }
        public decimal Quantity { get; set; }
        public decimal Amount { get; set; }
    }
}
