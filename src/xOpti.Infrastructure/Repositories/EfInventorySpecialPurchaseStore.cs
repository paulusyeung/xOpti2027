using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Builds the three Inventory Special Purchase Analysis cross-tabs from the
/// legacy rpt_pur_special view for the selected entry-date range.
/// </summary>
public sealed class EfInventorySpecialPurchaseStore(XOptiDbContext context)
    : IInventorySpecialPurchaseStore
{
    private const string AggregateSql = """
        SELECT i.brand_code AS "brand_code",
               COALESCE(i.brand_description, i.brand_code) AS "brand_name",
               i.class_code AS "class_code",
               COALESCE(i.class_name, i.class_code) AS "class_name",
               i.category_code AS "category_code",
               COALESCE(i.category_name, i.category_code) AS "category_name",
               SUM(COALESCE(i.qty, 0))::numeric AS "quantity",
               SUM(COALESCE(i.purchase, 0)) AS "cost"
        FROM public.rpt_pur_special AS i
        WHERE i.date_of_entry >= {0} AND i.date_of_entry < {1}
          AND ({2} OR i.category_code <> '12')
        GROUP BY i.brand_code, i.brand_description, i.class_code, i.class_name,
                 i.category_code, i.category_name
        """;

    private static readonly string[] Measures =
    {
        InventoryOnHandMeasures.Quantity,
        InventoryOnHandMeasures.Cost,
    };

    public async Task<InventoryOnHandSummaryDto> QueryAsync(
        DateOnly dateFrom, DateOnly dateTo, bool includeLocal, CancellationToken cancellationToken)
    {
        // The legacy selection form swaps reversed dates before printing.
        if (dateFrom > dateTo) (dateFrom, dateTo) = (dateTo, dateFrom);

        var aggregates = await context.Database
            .SqlQueryRaw<AggregateRow>(
                AggregateSql,
                dateFrom,
                dateTo.AddDays(1),
                includeLocal)
            .ToListAsync(cancellationToken);

        return new InventoryOnHandSummaryDto(new[]
        {
            BuildTogetherTab(aggregates),
            BuildSeparatelyTab(aggregates),
            BuildBrandsTab(aggregates),
        }, false);
    }

    private static InventoryOnHandSummaryTabDto BuildTogetherTab(
        IReadOnlyList<AggregateRow> aggregates)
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
            (rows, code) => rows
                .Where(row => code == "ALL" || row.CategoryCode == code)
                .Sum(row => row.Quantity),
            (rows, code) => rows
                .Where(row => code == "ALL" || row.CategoryCode == code)
                .Sum(row => row.Cost));

        return new InventoryOnHandSummaryTabDto(
            InventorySpecialPurchaseTabs.Together, "Frame + Sun Glasses", columns, rows);
    }

    private static InventoryOnHandSummaryTabDto BuildSeparatelyTab(
        IReadOnlyList<AggregateRow> aggregates)
    {
        var columns = BuildClassColumns(aggregates);
        var rows = BuildRows("TOTAL", "Total", aggregates, columns,
            (rows, code) => SumForCode(rows, code, quantity: true),
            (rows, code) => SumForCode(rows, code, quantity: false));
        return new InventoryOnHandSummaryTabDto(
            InventorySpecialPurchaseTabs.Separately, "Frame / Sun Glasses", columns, rows);
    }

    private static InventoryOnHandSummaryTabDto BuildBrandsTab(
        IReadOnlyList<AggregateRow> aggregates)
    {
        var columns = BuildClassColumns(aggregates);
        var rows = new List<InventoryOnHandSummaryRowDto>();
        foreach (var brand in aggregates
                     .GroupBy(row => row.BrandCode)
                     .OrderBy(group => group.First().BrandName, StringComparer.OrdinalIgnoreCase))
        {
            rows.AddRange(BuildRows(brand.Key, brand.First().BrandName,
                brand.ToList(), columns,
                (group, code) => SumForCode(group, code, quantity: true),
                (group, code) => SumForCode(group, code, quantity: false)));
        }
        rows.AddRange(BuildRows("TOTAL", "Total", aggregates, columns,
            (group, code) => SumForCode(group, code, quantity: true),
            (group, code) => SumForCode(group, code, quantity: false)));
        return new InventoryOnHandSummaryTabDto(
            InventorySpecialPurchaseTabs.Brands, "Brands", columns, rows);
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
        Func<IReadOnlyList<AggregateRow>, string, decimal> quantityFor,
        Func<IReadOnlyList<AggregateRow>, string, decimal> costFor)
    {
        var rows = new List<InventoryOnHandSummaryRowDto>();
        foreach (var measure in Measures)
        {
            var values = columns.ToDictionary(
                column => column.Code,
                column => measure == InventoryOnHandMeasures.Quantity
                    ? quantityFor(aggregates, column.Code)
                    : costFor(aggregates, column.Code),
                StringComparer.OrdinalIgnoreCase);
            var total = measure == InventoryOnHandMeasures.Quantity
                ? quantityFor(aggregates, "ALL")
                : costFor(aggregates, "ALL");
            rows.Add(new InventoryOnHandSummaryRowDto(
                rowCode, rowName, measure, values, total));
        }
        return rows;
    }

    private static decimal SumForCode(
        IReadOnlyList<AggregateRow> rows, string code, bool quantity)
    {
        Func<AggregateRow, decimal> value = row => quantity ? row.Quantity : row.Cost;
        if (code == "ALL") return rows.Sum(value);
        var parts = code.Split('|');
        if (parts.Length == 2 && parts[1] == "T")
        {
            return rows.Where(row => row.ClassCode == parts[0]).Sum(value);
        }
        return parts.Length == 2
            ? rows.Where(row => row.ClassCode == parts[0] && row.CategoryCode == parts[1])
                .Sum(value)
            : 0m;
    }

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
    }
}
