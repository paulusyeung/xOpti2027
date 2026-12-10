using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Builds the three legacy Inventory On Hand Summary cross-tabs: all sales
/// departments by class, then Accessories and Glasses by class and category.
/// </summary>
public sealed class EfInventoryOnHandSummaryStore(XOptiDbContext context)
    : IInventoryOnHandSummaryStore
{
    private const string AllSql = """
        SELECT d.department_code AS "row_code",
               COALESCE(d.department_name, d.department_code) AS "row_name",
               i.class_code AS "column_code",
               COALESCE(cl.class_name, i.class_code) AS "column_name",
               SUM(i.qty_total_on_hand)::numeric AS "quantity",
               SUM(i.average_cost * i.qty_total_on_hand) AS "cost",
               SUM(COALESCE(rp.least_selling_price, 0) * i.qty_total_on_hand) AS "lsp"
        FROM public.rpt_sales_dept_only AS d
        JOIN public.inventory AS i ON i.department_code = d.department_code
        LEFT JOIN public.class AS cl
          ON cl.department = i.department_code AND cl.class_code = i.class_code
        LEFT JOIN public.retail_price AS rp ON rp.sku = i.sku
        GROUP BY d.department_code, d.department_name, i.class_code, cl.class_name
        ORDER BY d.department_code, COALESCE(cl.class_name, i.class_code)
        """;

    private const string DepartmentSql = """
        SELECT cl.class_code AS "row_code",
               COALESCE(cl.class_name, i.class_code) AS "row_name",
               cat.category_code AS "column_code",
               COALESCE(cat.category_name, cat.category_code) AS "column_name",
               SUM(i.qty_total_on_hand)::numeric AS "quantity",
               SUM(i.average_cost * i.qty_total_on_hand) AS "cost",
               SUM(COALESCE(rp.least_selling_price, 0) * i.qty_total_on_hand) AS "lsp"
        FROM public.inventory AS i
        JOIN public.class AS cl
          ON cl.department = i.department_code AND cl.class_code = i.class_code
        LEFT JOIN public.category AS cat
          ON cat.department_code = i.department_code
         AND cat.class_code = i.class_code
         AND cat.category_code = i.category_code
        LEFT JOIN public.retail_price AS rp ON rp.sku = i.sku
        WHERE i.department_code = {0}
        GROUP BY cl.class_code, cl.class_name, i.class_code,
                 cat.category_code, cat.category_name
        ORDER BY COALESCE(cl.class_name, i.class_code), COALESCE(cat.category_name, cat.category_code)
        """;

    public async Task<InventoryOnHandSummaryDto> QueryAsync(
        bool includeLsp, CancellationToken cancellationToken)
    {
        var all = await context.Database
            .SqlQueryRaw<AggregateRow>(AllSql)
            .ToListAsync(cancellationToken);
        var accessories = await context.Database
            .SqlQueryRaw<AggregateRow>(DepartmentSql, "AC")
            .ToListAsync(cancellationToken);
        var glasses = await context.Database
            .SqlQueryRaw<AggregateRow>(DepartmentSql, "GL")
            .ToListAsync(cancellationToken);

        return new InventoryOnHandSummaryDto(new[]
        {
            BuildTab(InventoryOnHandTabs.All, "All Sales Departments", all, includeLsp),
            BuildTab(InventoryOnHandTabs.Accessories, "Accessories", accessories, includeLsp),
            BuildTab(InventoryOnHandTabs.Glasses, "Glasses", glasses, includeLsp),
        }, includeLsp);
    }

    private static InventoryOnHandSummaryTabDto BuildTab(
        string key, string title, IReadOnlyList<AggregateRow> aggregates, bool includeLsp)
    {
        // Both dimensions can reuse the same code in different parents (e.g.
        // category '11' under several classes), so key each column by its row
        // and column codes together.
        var normalized = aggregates.Select(row => new AggregateRow
        {
            RowCode = row.RowCode,
            RowName = row.RowName,
            ColumnCode = $"{row.RowCode}|{row.ColumnCode}",
            ColumnName = row.ColumnName,
            Quantity = row.Quantity,
            Cost = row.Cost,
            Lsp = row.Lsp,
        }).ToList();

        var columns = normalized
            .GroupBy(row => row.ColumnCode)
            .Select(group => new InventoryOnHandSummaryColumnDto(
                group.Key, group.Select(row => row.ColumnName)
                    .FirstOrDefault(name => name is not null) ?? group.Key))
            .OrderBy(column => column.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var rows = new List<InventoryOnHandSummaryRowDto>();
        foreach (var group in normalized
                     .GroupBy(row => row.RowCode)
                     .OrderBy(group => group.First().RowName, StringComparer.OrdinalIgnoreCase))
        {
            rows.AddRange(BuildRows(group.Key, group.First().RowName,
                group.ToList(), columns, includeLsp));
        }

        var totalLabel = key == InventoryOnHandTabs.All ? "Grand Total" : "Total";
        rows.AddRange(BuildRows("TOTAL", totalLabel, normalized, columns, includeLsp));
        return new InventoryOnHandSummaryTabDto(key, title, columns, rows);
    }

    private static IEnumerable<InventoryOnHandSummaryRowDto> BuildRows(
        string rowCode,
        string rowName,
        IReadOnlyList<AggregateRow> aggregates,
        IReadOnlyList<InventoryOnHandSummaryColumnDto> columns,
        bool includeLsp)
    {
        var byColumn = aggregates.ToDictionary(
            row => row.ColumnCode, row => row, StringComparer.OrdinalIgnoreCase);

        decimal ValueFor(string columnCode, string measure)
        {
            if (!byColumn.TryGetValue(columnCode, out var row)) return 0m;
            return measure switch
            {
                InventoryOnHandMeasures.Quantity => row.Quantity,
                InventoryOnHandMeasures.Cost => row.Cost,
                _ => row.Lsp,
            };
        }

        foreach (var measure in InventoryOnHandMeasures.Labels(includeLsp))
        {
            var values = columns.ToDictionary(
                column => column.Code,
                column => ValueFor(column.Code, measure),
                StringComparer.OrdinalIgnoreCase);
            yield return new InventoryOnHandSummaryRowDto(
                rowCode, rowName, measure, values, values.Values.Sum());
        }
    }

    private sealed class AggregateRow
    {
        public string RowCode { get; set; } = string.Empty;
        public string RowName { get; set; } = string.Empty;
        public string ColumnCode { get; set; } = string.Empty;
        public string ColumnName { get; set; } = string.Empty;
        public decimal Quantity { get; set; }
        public decimal Cost { get; set; }
        public decimal Lsp { get; set; }
    }
}
