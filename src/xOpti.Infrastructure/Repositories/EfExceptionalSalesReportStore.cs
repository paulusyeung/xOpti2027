using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Exceptional Sales Report: detail lines whose gross-margin percentage is
/// below the lower threshold or above the upper threshold ({@code @XQualify}
/// in the Crystal definition), selected by detail date.
/// </summary>
public sealed class EfExceptionalSalesReportStore(XOptiDbContext context)
    : IExceptionalSalesReportStore
{
    // Joins and ordering follow the Crystal SQL export. The selection adds
    // @XQualify: transaction type ending in "C", status "0", and the margin
    // percentage outside the inclusive [below, above] band (0 when the
    // sales amount is zero, per @GetMarginPct).
    private const string DetailSql = """
        SELECT h.tx_number AS "invoice_number",
               h.date_of_entry AS "date",
               h.ref_number AS "order_number",
               h.status AS "status",
               sp.staff_code AS "staff_code",
               c.salutation AS "salutation",
               c.first_name AS "first_name",
               c.last_name AS "last_name",
               d.sku AS "sku",
               b.brand_description AS "brand_description",
               d.qty::numeric AS "units",
               d.amount AS "sales_amount",
               d.qty * d.unit_cost AS "cost_amounts"
        FROM public.tx_header AS h
        INNER JOIN public.tx_details AS d ON d.tx_number = h.tx_number
        INNER JOIN public.tx_sale_person AS sp ON sp.tx_number = h.tx_number
        INNER JOIN public.customer AS c ON c.id = h.customer_id
        INNER JOIN public.inventory AS i ON i.sku = d.sku
        INNER JOIN public.staff AS s ON s.staff_code = sp.staff_code
        INNER JOIN public.brand AS b ON b.brand_code = i.brand_code
        WHERE d.date_of_entry >= {0} AND d.date_of_entry < {1}
          AND h.tx_type LIKE '%C'
          AND h.status = '0'
          AND (CASE WHEN d.amount <> 0
                    THEN (d.amount - d.qty * d.unit_cost) / d.amount * 100
                    ELSE 0 END < {2}
               OR CASE WHEN d.amount <> 0
                       THEN (d.amount - d.qty * d.unit_cost) / d.amount * 100
                       ELSE 0 END > {3})
        ORDER BY h.tx_type, h.tx_number, d.sku, d.row_no
        """;

    public async Task<ExceptionalSalesDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, decimal pctBelow, decimal pctAbove,
        CancellationToken cancellationToken)
    {
        if (dateFrom > dateTo) (dateFrom, dateTo) = (dateTo, dateFrom);
        if (pctBelow > pctAbove) (pctBelow, pctAbove) = (pctAbove, pctBelow);

        var details = await context.Database
            .SqlQueryRaw<DetailRow>(
                DetailSql,
                dateFrom,
                dateTo.AddDays(1),
                pctBelow,
                pctAbove)
            .ToListAsync(cancellationToken);

        var rows = new List<ExceptionalSalesRowDto>();
        var sequence = 0;
        foreach (var detail in details)
        {
            var margin = detail.SalesAmount - detail.CostAmounts;
            var marginPct = detail.SalesAmount == 0m
                ? 0m
                : Math.Round(margin / detail.SalesAmount * 100m, 2);
            rows.Add(new ExceptionalSalesRowDto(
                "detail", Next(ref sequence),
                InvoiceNumber(detail),
                detail.Date.ToString("yyyy-MM-dd"),
                detail.StaffCode,
                detail.OrderNumber ?? string.Empty,
                CustomerName(detail.Salutation, detail.FirstName, detail.LastName),
                Particulars(detail),
                detail.Sku,
                detail.Units,
                detail.SalesAmount,
                detail.CostAmounts,
                margin,
                marginPct));
        }

        return new ExceptionalSalesDto(
            dateFrom, dateTo, pctBelow, pctAbove, rows, rows.Count);
    }

    private static string Next(ref int sequence) => (++sequence).ToString("D6");

    // @GetInvoiceNumber: refunds (status "1") are annotated, though the
    // selection above only admits status "0" rows.
    private static string InvoiceNumber(DetailRow detail) =>
        detail.Status == "1"
            ? detail.InvoiceNumber + "\n  * Refund *"
            : detail.InvoiceNumber;

    // @BuildSKU: "N/A" for refunds, otherwise SKU with the brand appended.
    private static string Particulars(DetailRow detail)
    {
        if (detail.Status == "1") return "N/A";
        return detail.BrandDescription is null
            ? detail.Sku
            : detail.Sku + "/" + detail.BrandDescription;
    }

    // @GetCustomerName
    private static string CustomerName(string? salutation, string? firstName, string? lastName)
    {
        var name = string.IsNullOrWhiteSpace(salutation) ? string.Empty : salutation.Trim() + " ";
        if (string.IsNullOrWhiteSpace(lastName)) name += (firstName ?? string.Empty).Trim();
        else if (string.IsNullOrWhiteSpace(firstName)) name += lastName.Trim();
        else name += firstName.Trim() + "  " + lastName.Trim();
        return name.Trim();
    }

    private sealed class DetailRow
    {
        public string InvoiceNumber { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public string? OrderNumber { get; set; }
        public string? Status { get; set; }
        public string StaffCode { get; set; } = string.Empty;
        public string? Salutation { get; set; }
        public string? FirstName { get; set; }
        public string? LastName { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string? BrandDescription { get; set; }
        public decimal Units { get; set; }
        public decimal SalesAmount { get; set; }
        public decimal CostAmounts { get; set; }
    }
}
