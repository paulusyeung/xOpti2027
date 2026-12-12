using System.Globalization;
using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Builds the legacy Slow Movement Inventory Listing: inventory whose last
/// issue date is null or strictly before today minus the requested days.
/// </summary>
public sealed class EfSlowMovementReportStore(XOptiDbContext context) : ISlowMovementReportStore
{
    private const string FromClause = """
        FROM public.inventory AS i
        INNER JOIN public.supplier AS sup ON sup.supplier_code = i.supplier_code
        INNER JOIN public.category AS cat
          ON cat.department_code = i.department_code
         AND cat.class_code = i.class_code
         AND cat.category_code = i.category_code
        LEFT JOIN public.material AS mat ON mat.material_code = i.material_code
        INNER JOIN public.class AS cl
          ON cl.department = cat.department_code AND cl.class_code = cat.class_code
        INNER JOIN public.department AS dep ON dep.department_code = cl.department
        """;

    private const string SelectClause = """
        SELECT i.sku AS "sku",
               i.date_last_issued AS "last_issued",
               COALESCE(dep.department_name, i.department_code) AS "department_name",
               COALESCE(cl.class_name, i.class_code) AS "class_name",
               COALESCE(cat.category_name, i.category_code) AS "category_name",
               i.brand_code AS "brand_code",
               i.model AS "model",
               COALESCE(sup.supplier_name, i.supplier_code) AS "supplier_name",
               i.color AS "color",
               i.size AS "size",
               COALESCE(mat.material_description, i.material_code) AS "material_description",
               i.diameter AS "diameter",
               i.sphere AS "sphere",
               i.cylinder AS "cylinder",
               i.base_curve AS "base_curve",
               i.qty_total_on_hand AS "qty_on_hand",
               i.average_cost AS "unit_cost"
        """;

    private const string WhereClause = """
        WHERE i.date_last_issued IS NULL OR i.date_last_issued < {0}
        """;

    public async Task<SlowMovementPageDto> QueryAsync(
        long days,
        int page, int pageSize, string? sortBy, string? sortDirection,
        CancellationToken cancellationToken)
    {
        var (today, cutoff) = ResolveDates(days);
        var total = await context.Database
            .SqlQueryRaw<int>(
                "SELECT COUNT(*) AS \"Value\"\nFROM public.inventory AS i\n" + WhereClause,
                cutoff)
            .SingleAsync(cancellationToken);

        var direction = Direction(sortDirection);
        var rowsSql = SelectClause + "\n" + FromClause + "\n" + WhereClause + "\n"
            + OrderBy(sortBy, direction) + "\n"
            + "LIMIT {1} OFFSET {2}";
        var rows = await context.Database
            .SqlQueryRaw<SlowMovementRow>(rowsSql, cutoff, pageSize, (page - 1) * pageSize)
            .ToListAsync(cancellationToken);

        return Page(rows, total, days, today, cutoff);
    }

    public async Task<SlowMovementPageDto> QueryAllAsync(
        long days,
        string? sortBy, string? sortDirection,
        CancellationToken cancellationToken)
    {
        var (today, cutoff) = ResolveDates(days);
        var rowsSql = SelectClause + "\n" + FromClause + "\n" + WhereClause + "\n"
            + OrderBy(sortBy, Direction(sortDirection));
        var rows = await context.Database
            .SqlQueryRaw<SlowMovementRow>(rowsSql, cutoff)
            .ToListAsync(cancellationToken);

        return Page(rows, rows.Count, days, today, cutoff);
    }

    private static SlowMovementPageDto Page(
        IReadOnlyList<SlowMovementRow> rows, int total,
        long days, DateOnly today, DateOnly cutoff) => new(
            rows.Select(Map).ToList(), total, days,
            cutoff.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    private static (DateOnly Today, DateOnly Cutoff) ResolveDates(long days)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var maximumLookBack = today.DayNumber - DateOnly.MinValue.DayNumber;
        var maximumLookForward = DateOnly.MaxValue.DayNumber - today.DayNumber;
        var cutoff = days >= maximumLookBack
            ? DateOnly.MinValue
            : days <= -maximumLookForward
                ? DateOnly.MaxValue
                : today.AddDays((int)-days);
        return (today, cutoff);
    }

    private static string Direction(string? sortDirection) =>
        string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase)
            ? "DESC" : "ASC";

    private static string OrderBy(string? sortBy, string direction)
    {
        var key = (sortBy ?? "departmentName").ToLowerInvariant();
        if (key is "department" or "departmentname" or "brand" or "brandcode")
        {
            return $"ORDER BY i.department_code {direction}, i.class_code {direction}, "
                + $"i.category_code {direction}, i.brand_code {direction}, i.model {direction}, "
                + $"COALESCE(sup.supplier_name, i.supplier_code) {direction}, "
                + $"i.sphere {direction}, i.cylinder {direction}, i.base_curve {direction}, "
                + $"i.diameter {direction}, i.color {direction}, i.size {direction}, i.sku ASC";
        }

        var column = key switch
        {
            "sku" => "i.sku",
            "class" or "classname" => "COALESCE(cl.class_name, i.class_code)",
            "category" or "categoryname" => "COALESCE(cat.category_name, i.category_code)",
            "model" => "i.model",
            "supplier" or "suppliername" => "COALESCE(sup.supplier_name, i.supplier_code)",
            "color" => "i.color",
            "size" => "i.size",
            "material" or "materialdescription" => "COALESCE(mat.material_description, i.material_code)",
            "diameter" => "i.diameter",
            "sphere" or "sp" => "i.sphere",
            "cylinder" or "cy" => "i.cylinder",
            "basecurve" or "bc" => "i.base_curve",
            "lastissued" or "lsaledate" or "lastsalesdate" => "i.date_last_issued",
            "qtyonhand" or "quantity" => "i.qty_total_on_hand",
            "unitcost" => "i.average_cost",
            "totalcost" => "i.average_cost * i.qty_total_on_hand",
            _ => "i.sku",
        };
        return $"ORDER BY {column} {direction}, i.sku ASC";
    }

    private static SlowMovementRowDto Map(SlowMovementRow row) => new(
        row.Sku,
        row.LastIssued?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        row.DepartmentName,
        row.ClassName,
        row.CategoryName,
        row.BrandCode,
        row.Model,
        row.SupplierName,
        row.Color,
        row.Size,
        row.MaterialDescription,
        row.Diameter,
        row.Sphere,
        row.Cylinder,
        row.BaseCurve,
        row.QtyOnHand,
        row.UnitCost,
        decimal.Round(row.UnitCost * row.QtyOnHand, 2));

    private sealed class SlowMovementRow
    {
        public string Sku { get; set; } = string.Empty;
        public DateTime? LastIssued { get; set; }
        public string? DepartmentName { get; set; }
        public string? ClassName { get; set; }
        public string? CategoryName { get; set; }
        public string? BrandCode { get; set; }
        public string? Model { get; set; }
        public string? SupplierName { get; set; }
        public string? Color { get; set; }
        public string? Size { get; set; }
        public string? MaterialDescription { get; set; }
        public double? Diameter { get; set; }
        public double? Sphere { get; set; }
        public double? Cylinder { get; set; }
        public double? BaseCurve { get; set; }
        public int QtyOnHand { get; set; }
        public decimal UnitCost { get; set; }
    }
}
