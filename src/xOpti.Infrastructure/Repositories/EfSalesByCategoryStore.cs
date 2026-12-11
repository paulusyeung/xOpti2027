using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Sales by Category: the legacy OlapCategorySummary list with monthly
/// breakouts and a grand total whose percentages are relative to total margin.
/// </summary>
public sealed class EfSalesByCategoryStore(XOptiDbContext context) : ISalesByCategoryStore
{
    private const string DetailSql = """
        SELECT o.class_name AS "class_name",
               o.category_name AS "category_name",
               o.year AS "year",
               o.month AS "month",
               COALESCE(o.units, 0)::numeric AS "units",
               COALESCE(o.sales, 0) AS "sales",
               COALESCE(o.cost, 0) AS "cost",
               COALESCE(o.margin, 0) AS "margin"
        FROM public.olap_category_summary AS o
        ORDER BY o.year, o.month, o.class_name, o.category_name
        """;

    private static readonly string[] MonthNames =
    {
        "January", "February", "March", "April", "May", "June",
        "July", "August", "September", "October", "November", "December",
    };

    public async Task<SalesByCategoryDto> QueryAsync(CancellationToken cancellationToken)
    {
        var details = await context.Database
            .SqlQueryRaw<DetailRow>(DetailSql)
            .ToListAsync(cancellationToken);

        var totalMargin = details.Sum(row => row.Margin);
        var rows = new List<SalesByCategoryRowDto>();
        var sequence = 0;
        foreach (var month in details.GroupBy(row => (row.Year, row.Month)))
        {
            var label = MonthLabel(month.Key.Year, month.Key.Month);
            rows.Add(new SalesByCategoryRowDto(
                "monthHeader", Next(ref sequence), label, 0m, 0m, 0m, 0m, 0m));

            foreach (var detail in month)
            {
                rows.Add(new SalesByCategoryRowDto(
                    "detail", Next(ref sequence),
                    detail.CategoryName + " - " + detail.ClassName,
                    detail.Units, detail.Sales, detail.Cost, detail.Margin,
                    Percent(detail.Margin, totalMargin)));
            }

            var monthMargin = month.Sum(row => row.Margin);
            rows.Add(new SalesByCategoryRowDto(
                "monthly", Next(ref sequence), label,
                month.Sum(row => row.Units),
                month.Sum(row => row.Sales),
                month.Sum(row => row.Cost),
                monthMargin,
                Percent(monthMargin, totalMargin)));
        }

        rows.Add(new SalesByCategoryRowDto(
            "total", Next(ref sequence), "Grand Total",
            details.Sum(row => row.Units),
            details.Sum(row => row.Sales),
            details.Sum(row => row.Cost),
            totalMargin,
            totalMargin == 0m ? 0m : 100m));

        return new SalesByCategoryDto(
            rows,
            details.Sum(row => row.Units),
            details.Sum(row => row.Sales),
            details.Sum(row => row.Cost),
            totalMargin);
    }

    private static string Next(ref int sequence) => (++sequence).ToString("D6");

    private static string MonthLabel(int year, int month) =>
        (month >= 1 && month <= MonthNames.Length ? MonthNames[month - 1] : "Unknown")
        + ", " + year;

    private static decimal Percent(decimal margin, decimal totalMargin) =>
        totalMargin == 0m ? 0m : Math.Round(margin / totalMargin * 100m, 2);

    private sealed class DetailRow
    {
        public string ClassName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public int Year { get; set; }
        public int Month { get; set; }
        public decimal Units { get; set; }
        public decimal Sales { get; set; }
        public decimal Cost { get; set; }
        public decimal Margin { get; set; }
    }
}
