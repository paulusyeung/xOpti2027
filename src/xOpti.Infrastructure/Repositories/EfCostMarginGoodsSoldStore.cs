using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Builds the legacy Report &gt; Sales &gt; Cost and Margin of Goods Sold from
/// the OlapSales view, filtered by inventory department/class/category.
/// </summary>
public sealed class EfCostMarginGoodsSoldStore(XOptiDbContext context) : ICostMarginReportStore
{
    private const string FromClause = """
        FROM public.olap_sales AS o
        INNER JOIN public.inventory AS i ON i.sku = o.sku
        INNER JOIN public.supplier AS sup ON sup.supplier_code = i.supplier_code
        INNER JOIN public.category AS cat
          ON cat.department_code = i.department_code
         AND cat.class_code = i.class_code
         AND cat.category_code = i.category_code
        INNER JOIN public.material AS mat ON mat.material_code = i.material_code
        INNER JOIN public.class AS cl
          ON cl.department = cat.department_code AND cl.class_code = cat.class_code
        INNER JOIN public.department AS dep ON dep.department_code = cl.department
        """;

    private const string SelectClause = """
        SELECT i.sku AS "sku",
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
               COALESCE(o.units, 0)::numeric AS "quantity",
               COALESCE(o.sales, 0) AS "sales_amount",
               COALESCE(o.cost, 0) AS "total_cost",
               COALESCE(o.margin, 0) AS "gross_margin"
        """;

    public async Task<CostMarginPageDto> QueryAsync(
        string? department, string? classCode, string? category,
        int page, int pageSize, string? sortBy, string? sortDirection,
        CancellationToken cancellationToken)
    {
        var (where, filters) = BuildWhere(department, classCode, category);
        var aggregate = await QueryAggregateAsync(where, filters, cancellationToken);

        var direction = Direction(sortDirection);
        var rowsSql = SelectClause + "\n" + FromClause + "\n" + where + "\n"
            + OrderBy(sortBy, direction) + "\n"
            + $"LIMIT {{{filters.Length}}} OFFSET {{{filters.Length + 1}}}";
        var parameters = filters.Concat<object>(new object[] { pageSize, (page - 1) * pageSize }).ToArray();
        var rows = await context.Database
            .SqlQueryRaw<CostMarginRow>(rowsSql, parameters)
            .ToListAsync(cancellationToken);

        return Page(rows, aggregate);
    }

    public async Task<CostMarginPageDto> QueryAllAsync(
        string? department, string? classCode, string? category,
        string? sortBy, string? sortDirection,
        CancellationToken cancellationToken)
    {
        var (where, filters) = BuildWhere(department, classCode, category);
        var aggregate = await QueryAggregateAsync(where, filters, cancellationToken);

        var rowsSql = SelectClause + "\n" + FromClause + "\n" + where + "\n"
            + OrderBy(sortBy, Direction(sortDirection));
        var rows = await context.Database
            .SqlQueryRaw<CostMarginRow>(rowsSql, filters)
            .ToListAsync(cancellationToken);

        return Page(rows, aggregate);
    }

    public async Task<InsufficientStockOptionsDto> GetOptionsAsync(
        CancellationToken cancellationToken)
    {
        var departments = await context.Departments.AsNoTracking()
            .OrderBy(row => row.DepartmentName)
            .Select(row => new InventoryReportOptionDto(
                row.DepartmentCode, row.DepartmentName ?? row.DepartmentCode, null))
            .ToListAsync(cancellationToken);

        var classes = await context.Classes.AsNoTracking()
            .OrderBy(row => row.ClassName)
            .Select(row => new InventoryReportOptionDto(
                row.ClassCode, row.ClassName ?? row.ClassCode, row.Department))
            .ToListAsync(cancellationToken);

        var categories = await context.Categories.AsNoTracking()
            .OrderBy(row => row.CategoryName)
            .Select(row => new InventoryReportOptionDto(
                row.CategoryCode,
                row.CategoryName ?? row.CategoryCode,
                row.DepartmentCode + "/" + row.ClassCode))
            .ToListAsync(cancellationToken);

        return new InsufficientStockOptionsDto(departments, classes, categories);
    }

    public async Task<CostMarginSelectionNamesDto> GetSelectionNamesAsync(
        string? department, string? classCode, string? category,
        CancellationToken cancellationToken)
    {
        var departmentName = string.IsNullOrWhiteSpace(department)
            ? null
            : await context.Departments.AsNoTracking()
                .Where(row => row.DepartmentCode == department.Trim())
                .Select(row => row.DepartmentName)
                .FirstOrDefaultAsync(cancellationToken);

        string? className = null;
        if (!string.IsNullOrWhiteSpace(classCode))
        {
            var code = classCode.Trim();
            className = await context.Classes.AsNoTracking()
                .Where(row => row.ClassCode == code
                    && (department == null || row.Department == department.Trim()))
                .Select(row => row.ClassName)
                .FirstOrDefaultAsync(cancellationToken);
        }

        string? categoryName = null;
        if (!string.IsNullOrWhiteSpace(category))
        {
            var code = category.Trim();
            categoryName = await context.Categories.AsNoTracking()
                .Where(row => row.CategoryCode == code
                    && (department == null || row.DepartmentCode == department.Trim())
                    && (classCode == null || row.ClassCode == classCode.Trim()))
                .Select(row => row.CategoryName)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return new CostMarginSelectionNamesDto(departmentName, className, categoryName);
    }

    private async Task<AggregateRow> QueryAggregateAsync(
        string where, object[] filters, CancellationToken cancellationToken)
    {
        var sql = """
            SELECT COUNT(*) AS "count",
                   COALESCE(SUM(o.units), 0)::numeric AS "quantity",
                   COALESCE(SUM(o.sales), 0) AS "sales",
                   COALESCE(SUM(o.cost), 0) AS "cost",
                   COALESCE(SUM(o.margin), 0) AS "margin"
            """ + "\n" + FromClause + "\n" + where;
        return await context.Database
            .SqlQueryRaw<AggregateRow>(sql, filters)
            .SingleAsync(cancellationToken);
    }

    private static CostMarginPageDto Page(IReadOnlyList<CostMarginRow> rows, AggregateRow aggregate) => new(
        rows.Select(row => Map(row, aggregate.Margin)).ToList(),
        aggregate.Count,
        aggregate.Quantity,
        aggregate.Sales,
        aggregate.Cost,
        aggregate.Margin);

    private static CostMarginRowDto Map(CostMarginRow row, decimal totalMargin) => new(
        row.Sku,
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
        row.Quantity,
        row.SalesAmount,
        row.TotalCost,
        row.GrossMargin,
        totalMargin == 0m ? 0m : Math.Round(row.GrossMargin / totalMargin * 100m, 2));

    private static (string Where, object[] Values) BuildWhere(
        string? department, string? classCode, string? category)
    {
        var values = new List<object>();
        var conditions = new List<string>();

        void Equal(string column, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            values.Add(value.Trim());
            conditions.Add($"{column} = {{{values.Count - 1}}}");
        }

        Equal("i.department_code", department);
        Equal("i.class_code", classCode);
        Equal("i.category_code", category);

        return (conditions.Count == 0
            ? string.Empty
            : "WHERE " + string.Join("\n  AND ", conditions), values.ToArray());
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
            "quantity" => "o.units",
            "salesamount" or "sales" => "o.sales",
            "totalcost" => "o.cost",
            "grossmargin" or "margin" or "percentintotalsales" => "o.margin",
            _ => "i.sku",
        };
        return $"ORDER BY {column} {direction}, i.sku ASC";
    }

    private sealed class AggregateRow
    {
        public int Count { get; set; }
        public decimal Quantity { get; set; }
        public decimal Sales { get; set; }
        public decimal Cost { get; set; }
        public decimal Margin { get; set; }
    }

    private sealed class CostMarginRow
    {
        public string Sku { get; set; } = string.Empty;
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
        public decimal Quantity { get; set; }
        public decimal SalesAmount { get; set; }
        public decimal TotalCost { get; set; }
        public decimal GrossMargin { get; set; }
    }
}
