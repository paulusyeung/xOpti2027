using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// OLAP Sales by LSP feed: sale lines from the legacy "OlapSalesLSP"
/// record source (OLAPSalesByLSP.frm), selected by header date range.
/// Replicates the migrated public.olap_sales_lsp view over the base
/// tables — RC invoices plus RS refunds against RC invoices, with
/// dimension names from inventory's department/class/category,
/// supplier and brand. LSP cost is qty × unit LSP. The pivot
/// component aggregates these lines into the legacy
/// Year/Month/Quarter × Department…Size layout.
/// </summary>
public sealed class EfOlapSalesByLspStore(XOptiDbContext context) : IOlapSalesByLspStore
{
    internal const int RowCap = 20_000;

    private const string DetailSql = """
        SELECT COALESCE(dpt.department_name, '') AS "department",
               COALESCE(cls.class_name, '') AS "class",
               COALESCE(cat.category_name, '') AS "category",
               COALESCE(sup.supplier_name, '') AS "supplier",
               COALESCE(br.brand_description, '') AS "brand",
               COALESCE(i.model, '') AS "model",
               COALESCE(i.color, '') AS "color",
               COALESCE(i.size, '') AS "size",
               EXTRACT(YEAR FROM h.date_of_entry)::int AS "year",
               EXTRACT(MONTH FROM h.date_of_entry)::int AS "month",
               EXTRACT(QUARTER FROM h.date_of_entry)::int AS "quarter",
               d.qty AS "qty",
               d.qty * d.unit_lsp AS "lsp",
               d.amount AS "sales",
               d.amount - d.qty * d.unit_lsp AS "margin"
        FROM public.tx_header AS h
        INNER JOIN public.tx_details AS d ON d.tx_number = h.tx_number
        LEFT JOIN public.inventory AS i ON i.sku = d.sku
        LEFT JOIN public.supplier AS sup ON sup.supplier_code = i.supplier_code
        LEFT JOIN public.brand AS br ON br.brand_code = i.brand_code
        LEFT JOIN public.category AS cat
            ON cat.category_code = i.category_code
           AND cat.class_code = i.class_code
           AND cat.department_code = i.department_code
        LEFT JOIN public.class AS cls
            ON cls.class_code = cat.class_code
           AND cls.department = cat.department_code
        LEFT JOIN public.department AS dpt
            ON dpt.department_code = cls.department
        WHERE (h.tx_type = 'RC'
               OR (h.tx_type = 'RS' AND h.ref_number LIKE 'RC%'))
          AND h.date_of_entry >= {0} AND h.date_of_entry < {1}
        ORDER BY h.date_of_entry, h.tx_number, d.row_no
        LIMIT {2}
        """;

    public async Task<OlapSalesByLspDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, CancellationToken cancellationToken)
    {
        if (dateFrom > dateTo) (dateFrom, dateTo) = (dateTo, dateFrom);

        var rows = await context.Database
            .SqlQueryRaw<DetailRow>(DetailSql, dateFrom, dateTo.AddDays(1), RowCap + 1)
            .ToListAsync(cancellationToken);

        var truncated = rows.Count > RowCap;
        if (truncated) rows.RemoveAt(rows.Count - 1);

        return new OlapSalesByLspDto(
            dateFrom, dateTo,
            rows.Select(row => new OlapSalesByLspRowDto(
                row.Department, row.Class, row.Category, row.Supplier,
                row.Brand, row.Model, row.Color, row.Size,
                row.Year, row.Month, row.Quarter,
                row.Qty, row.Lsp, row.Sales, row.Margin)).ToList(),
            truncated, RowCap);
    }

    private sealed class DetailRow
    {
        public string Department { get; set; } = string.Empty;
        public string Class { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Supplier { get; set; } = string.Empty;
        public string Brand { get; set; } = string.Empty;
        public string Model { get; set; } = string.Empty;
        public string Color { get; set; } = string.Empty;
        public string Size { get; set; } = string.Empty;
        public int Year { get; set; }
        public int Month { get; set; }
        public int Quarter { get; set; }
        public int Qty { get; set; }
        public decimal Lsp { get; set; }
        public decimal Sales { get; set; }
        public decimal Margin { get; set; }
    }
}
