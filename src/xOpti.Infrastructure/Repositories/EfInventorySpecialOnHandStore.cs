using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Builds the three Inventory Special On Hand Analysis cross-tabs: frame and
/// sunglasses together, separated, and by brand.
/// </summary>
public sealed class EfInventorySpecialOnHandStore(XOptiDbContext context)
    : IInventorySpecialOnHandStore
{
    private const string AggregateSql = """
        SELECT i.brand_code AS "brand_code",
               COALESCE(b.brand_description, i.brand_code) AS "brand_name",
               i.class_code AS "class_code",
               COALESCE(cl.class_name, i.class_code) AS "class_name",
               i.category_code AS "category_code",
               COALESCE(cat.category_name, i.category_code) AS "category_name",
               SUM(i.qty_total_on_hand)::numeric AS "quantity",
               SUM(i.average_cost * i.qty_total_on_hand) AS "cost",
               SUM(COALESCE(rp.least_selling_price, 0) * i.qty_total_on_hand) AS "lsp"
        FROM public.rpt_oh_special AS i
        LEFT JOIN public.brand AS b ON b.brand_code = i.brand_code
        LEFT JOIN public.class AS cl
          ON cl.department = i.department_code AND cl.class_code = i.class_code
        LEFT JOIN public.category AS cat
          ON cat.department_code = i.department_code
         AND cat.class_code = i.class_code
         AND cat.category_code = i.category_code
        LEFT JOIN public.retail_price AS rp ON rp.sku = i.sku
        WHERE {0} OR i.category_code <> '12'
        GROUP BY i.brand_code, b.brand_description, i.class_code, cl.class_name,
                 i.category_code, cat.category_name
        """;

    public async Task<InventoryOnHandSummaryDto> QueryAsync(
        bool includeLocal, bool includeLsp, CancellationToken cancellationToken)
    {
        var aggregates = await context.Database
            .SqlQueryRaw<AggregateRow>(AggregateSql, includeLocal)
            .ToListAsync(cancellationToken);

        return new InventoryOnHandSummaryDto(new[]
        {
            BuildTogetherTab(aggregates, includeLsp),
            BuildSeparatelyTab(aggregates, includeLsp),
            BuildBrandsTab(aggregates, includeLsp),
        }, includeLsp);
    }

    private static InventoryOnHandSummaryTabDto BuildTogetherTab(
        IReadOnlyList<AggregateRow> aggregates, bool includeLsp)
    {
        var columns = aggregates
            .GroupBy(row => row.CategoryCode)
            .Select(group => new InventoryOnHandSummaryColumnDto(
                group.Key, group.First().CategoryName))
            .OrderBy(column => CategoryRank(column.Code))
            .ThenBy(column => column.Name, StringComparer.OrdinalIgnoreCase)
            .Append(new InventoryOnHandSummaryColumnDto("ALL", "Total"))
            .ToList();

        var rows = BuildRows("TOTAL", "Total", aggregates, columns,
            (rows, code, measure) => rows
                .Where(row => code == "ALL" || row.CategoryCode == code)
                .Sum(row => Value(row, measure)), includeLsp);

        return new InventoryOnHandSummaryTabDto(
            InventorySpecialOnHandTabs.Together, "Frame + Sun Glasses", columns, rows);
    }

    private static InventoryOnHandSummaryTabDto BuildSeparatelyTab(
        IReadOnlyList<AggregateRow> aggregates, bool includeLsp)
    {
        var columns = BuildClassColumns(aggregates);
        var rows = BuildRows("TOTAL", "Total", aggregates, columns,
            (rows, code, measure) => SumForCode(rows, code, measure), includeLsp);
        return new InventoryOnHandSummaryTabDto(
            InventorySpecialOnHandTabs.Separately, "Frame / Sun Glasses", columns, rows);
    }

    private static InventoryOnHandSummaryTabDto BuildBrandsTab(
        IReadOnlyList<AggregateRow> aggregates, bool includeLsp)
    {
        var columns = BuildClassColumns(aggregates);
        var rows = new List<InventoryOnHandSummaryRowDto>();
        foreach (var brand in aggregates
                     .GroupBy(row => row.BrandCode)
                     .OrderBy(group => group.First().BrandName, StringComparer.OrdinalIgnoreCase))
        {
            rows.AddRange(BuildRows(brand.Key, brand.First().BrandName,
                brand.ToList(), columns, SumForCode, includeLsp));
        }
        rows.AddRange(BuildRows("TOTAL", "Total", aggregates, columns, SumForCode, includeLsp));
        return new InventoryOnHandSummaryTabDto(
            InventorySpecialOnHandTabs.Brands, "Brands", columns, rows);
    }

    private static List<InventoryOnHandSummaryColumnDto> BuildClassColumns(
        IReadOnlyList<AggregateRow> aggregates)
    {
        var columns = new List<InventoryOnHandSummaryColumnDto>();
        foreach (var classGroup in aggregates
                     .GroupBy(row => row.ClassCode)
                     .OrderBy(group => group.Key == "FM" ? 0 : group.Key == "SS" ? 1 : 2))
        {
            var classCode = classGroup.Key;
            var className = classGroup.First().ClassName;
            foreach (var category in classGroup
                         .GroupBy(row => row.CategoryCode)
                         .OrderBy(group => CategoryRank(group.Key))
                         .ThenBy(group => group.First().CategoryName, StringComparer.OrdinalIgnoreCase))
            {
                columns.Add(new InventoryOnHandSummaryColumnDto(
                    $"{classCode}|{category.Key}", $"{className} {category.First().CategoryName}"));
            }
            columns.Add(new InventoryOnHandSummaryColumnDto($"{classCode}|T", $"{className} Total"));
        }
        columns.Add(new InventoryOnHandSummaryColumnDto("ALL", "Grand Total"));
        return columns;
    }

    private static List<InventoryOnHandSummaryRowDto> BuildRows(
        string rowCode, string rowName, IReadOnlyList<AggregateRow> aggregates,
        IReadOnlyList<InventoryOnHandSummaryColumnDto> columns,
        Func<IReadOnlyList<AggregateRow>, string, string, decimal> valueFor,
        bool includeLsp)
    {
        var rows = new List<InventoryOnHandSummaryRowDto>();
        foreach (var measure in InventoryOnHandMeasures.Labels(includeLsp))
        {
            var values = columns.ToDictionary(
                column => column.Code,
                column => valueFor(aggregates, column.Code, measure),
                StringComparer.OrdinalIgnoreCase);
            rows.Add(new InventoryOnHandSummaryRowDto(
                rowCode, rowName, measure, values,
                valueFor(aggregates, "ALL", measure)));
        }
        return rows;
    }

    private static decimal SumForCode(
        IReadOnlyList<AggregateRow> rows, string code, string measure)
    {
        if (code == "ALL") return rows.Sum(row => Value(row, measure));
        var parts = code.Split('|');
        if (parts.Length == 2 && parts[1] == "T")
        {
            return rows.Where(row => row.ClassCode == parts[0]).Sum(row => Value(row, measure));
        }
        return parts.Length == 2
            ? rows.Where(row => row.ClassCode == parts[0] && row.CategoryCode == parts[1])
                .Sum(row => Value(row, measure))
            : 0m;
    }

    private static decimal Value(AggregateRow row, string measure) => measure switch
    {
        InventoryOnHandMeasures.Quantity => row.Quantity,
        InventoryOnHandMeasures.Cost => row.Cost,
        _ => row.Lsp,
    };

    private static int CategoryRank(string code) => code switch
    {
        "11" => 0, // Bonus
        "12" => 1, // LOCAL
        "10" => 2, // Non-Bonus
        _ => 3,
    };

    private sealed class AggregateRow
    {
        public string BrandCode { get; set; } = string.Empty;
        public string BrandName { get; set; } = string.Empty;
        public string ClassCode { get; set; } = string.Empty;
        public string ClassName { get; set; } = string.Empty;
        public string CategoryCode { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public decimal Quantity { get; set; }
        public decimal Cost { get; set; }
        public decimal Lsp { get; set; }
    }
}
