using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Re-stocking Report: RS returns against an original RC invoice, with both
/// the header and the detail dates inside the selected period.
/// </summary>
public sealed class EfRestockingReportStore(XOptiDbContext context) : IRestockingReportStore
{
    private const string DetailSql = """
        SELECT h.tx_number AS "number",
               d.date_of_entry AS "date",
               sp.staff_code AS "staff_code",
               h.ref_number AS "invoice_number",
               c.salutation AS "salutation",
               c.first_name AS "first_name",
               c.last_name AS "last_name",
               i.sku AS "sku",
               cat.category_name AS "category_name",
               COALESCE(b.brand_description, i.brand_code) AS "brand_name",
               ABS(d.qty)::numeric AS "quantity",
               ABS(d.unit_cost) AS "unit_cost",
               ABS(d.qty) * ABS(d.unit_cost) AS "cost_amounts"
        FROM public.tx_header AS h
        INNER JOIN public.tx_sale_person AS sp ON sp.tx_number = h.tx_number
        INNER JOIN public.tx_details AS d ON d.tx_number = h.tx_number
        INNER JOIN public.customer AS c ON c.id = h.customer_id
        INNER JOIN public.inventory AS i ON i.sku = d.sku
        INNER JOIN public.staff AS s ON s.staff_code = sp.staff_code
        INNER JOIN public.category AS cat
          ON cat.department_code = i.department_code
         AND cat.class_code = i.class_code
         AND cat.category_code = i.category_code
        INNER JOIN public.brand AS b ON b.brand_code = i.brand_code
        WHERE h.tx_type = 'RS'
          AND h.ref_number LIKE 'RC%'
          AND h.date_of_entry >= {0} AND h.date_of_entry < {1}
          AND d.date_of_entry >= {0} AND d.date_of_entry < {1}
        ORDER BY d.date_of_entry, h.tx_number, i.sku, d.row_no
        """;

    public async Task<RestockingReportDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken)
    {
        if (dateFrom > dateTo) (dateFrom, dateTo) = (dateTo, dateFrom);

        var details = await context.Database
            .SqlQueryRaw<DetailRow>(
                DetailSql,
                dateFrom,
                dateTo.AddDays(1))
            .ToListAsync(cancellationToken);

        var rows = new List<RestockingReportRowDto>();
        var sequence = 0;
        foreach (var group in details.GroupBy(row => row.Date).OrderBy(group => group.Key))
        {
            foreach (var detail in group)
            {
                rows.Add(new RestockingReportRowDto(
                    "detail", Next(ref sequence),
                    detail.Number,
                    detail.Date.ToString("yyyy-MM-dd"),
                    detail.StaffCode,
                    detail.InvoiceNumber,
                    CustomerName(detail.Salutation, detail.FirstName, detail.LastName),
                    Particular(detail),
                    detail.Sku,
                    detail.Quantity,
                    detail.UnitCost,
                    detail.CostAmounts));
            }

            rows.Add(new RestockingReportRowDto(
                "daily", Next(ref sequence),
                detailDate(group.Key),
                string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty,
                group.Sum(row => row.Quantity),
                0m,
                group.Sum(row => row.CostAmounts)));
        }

        rows.Add(new RestockingReportRowDto(
            "total", Next(ref sequence),
            "Grand Total", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty,
            details.Sum(row => row.Quantity),
            0m,
            details.Sum(row => row.CostAmounts)));

        return new RestockingReportDto(
            dateFrom, dateTo, rows,
            details.Sum(row => row.Quantity),
            details.Sum(row => row.CostAmounts));
    }

    private static string Next(ref int sequence) =>
        (++sequence).ToString("D6");

    private static string detailDate(DateTime date) => date.ToString("yyyy-MM-dd");

    private static string CustomerName(string? salutation, string? firstName, string? lastName)
    {
        var name = string.IsNullOrWhiteSpace(salutation) ? string.Empty : salutation.Trim() + " ";
        if (string.IsNullOrWhiteSpace(lastName)) name += (firstName ?? string.Empty).Trim();
        else if (string.IsNullOrWhiteSpace(firstName)) name += lastName.Trim();
        else name += firstName.Trim() + "  " + lastName.Trim();
        return name.Trim();
    }

    private static string Particular(DetailRow row)
    {
        var prefix = string.IsNullOrWhiteSpace(row.CategoryName)
            ? string.Empty
            : row.CategoryName + "    :   ";
        var brand = string.IsNullOrWhiteSpace(row.BrandName)
            ? string.Empty
            : " / " + row.BrandName;
        return prefix + "SKU# " + row.Sku + brand;
    }

    private sealed class DetailRow
    {
        public string Number { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public string StaffCode { get; set; } = string.Empty;
        public string InvoiceNumber { get; set; } = string.Empty;
        public string? Salutation { get; set; }
        public string? FirstName { get; set; }
        public string? LastName { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string? CategoryName { get; set; }
        public string? BrandName { get; set; }
        public decimal Quantity { get; set; }
        public decimal UnitCost { get; set; }
        public decimal CostAmounts { get; set; }
    }
}
