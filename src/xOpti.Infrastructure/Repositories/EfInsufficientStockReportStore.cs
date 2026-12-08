using Microsoft.EntityFrameworkCore;
using xOpti.Application.Reporting;
using xOpti.Infrastructure.Persistence;

namespace xOpti.Infrastructure.Repositories;

/// <summary>
/// Builds the legacy Report &gt; Inventory &gt; Insufficient Stock Listing:
/// inventory rows whose open sales-order quantity exceeds the quantity on
/// hand, joined to the descriptive department/class/category/brand/supplier/
/// material records.
/// </summary>
public sealed class EfInsufficientStockReportStore(XOptiDbContext context)
    : IInsufficientStockReportStore
{
    /// <summary>
    /// Legacy "On Order": open sales-order lines (status 0 = outstanding,
    /// 1 = on hold), the same open documents the prescription reminder uses.
    /// Computed live instead of reading the stale legacy qty_sale_order column;
    /// the aggregate is built once instead of per inventory row.
    /// </summary>
    private const string OnOrderJoin = """
        LEFT JOIN (
            SELECT d.sku, SUM(d.qty)::int AS qty
            FROM public.tx_details AS d
            JOIN public.tx_header AS h
              ON h.tx_type = d.tx_type AND h.tx_number = d.tx_number
            WHERE h.tx_type = 'SA' AND h.status IN ('0', '1')
            GROUP BY d.sku
        ) AS o ON o.sku = i.sku
        """;

    private const string OnOrder = "COALESCE(o.qty, 0)";

    private const string FromClause = """
        FROM public.inventory AS i
        LEFT JOIN public.department AS dep ON dep.department_code = i.department_code
        LEFT JOIN public.class AS cl
          ON cl.department = i.department_code AND cl.class_code = i.class_code
        LEFT JOIN public.category AS cat
          ON cat.department_code = i.department_code
         AND cat.class_code = i.class_code
         AND cat.category_code = i.category_code
        LEFT JOIN public.brand AS b ON b.brand_code = i.brand_code
        LEFT JOIN public.supplier AS sup ON sup.supplier_code = i.supplier_code
        LEFT JOIN public.material AS mat ON mat.material_code = i.material_code
        """;

    public async Task<InsufficientStockPageDto> QueryAsync(
        string? department,
        string? classCode,
        string? category,
        int page,
        int pageSize,
        string? sortBy,
        string? sortDirection,
        CancellationToken cancellationToken)
    {
        var filters = new List<object>();
        var conditions = new List<string> { $"{OnOrder} > i.qty_total_on_hand" };
        if (!string.IsNullOrWhiteSpace(department))
        {
            filters.Add(department.Trim());
            conditions.Add($"i.department_code = {{{filters.Count - 1}}}");
        }

        if (!string.IsNullOrWhiteSpace(classCode))
        {
            filters.Add(classCode.Trim());
            conditions.Add($"i.class_code = {{{filters.Count - 1}}}");
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            filters.Add(category.Trim());
            conditions.Add($"i.category_code = {{{filters.Count - 1}}}");
        }

        var where = "WHERE " + string.Join("\n  AND ", conditions);

        var countSql = $"SELECT COUNT(*) AS \"Value\"\nFROM public.inventory AS i\n{OnOrderJoin}\n{where}";
        var total = await context.Database
            .SqlQueryRaw<int>(countSql, filters.ToArray())
            .SingleAsync(cancellationToken);

        var direction = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase)
            ? "DESC"
            : "ASC";
        var orderColumn = SortColumn(sortBy);
        var offsetIndex = filters.Count + 1;
        var rowsSql = SelectClause + "\n" + FromClause + "\n" + OnOrderJoin + "\n" + where + "\n"
            + $"ORDER BY {orderColumn} {direction}, i.sku ASC\n"
            + $"LIMIT {{{filters.Count}}} OFFSET {{{offsetIndex}}}";
        var parameters = filters.Concat<object>(new object[] { pageSize, (page - 1) * pageSize }).ToArray();
        var rows = await context.Database
            .SqlQueryRaw<StockRow>(rowsSql, parameters)
            .ToListAsync(cancellationToken);

        return new InsufficientStockPageDto(rows.Select(Map).ToList(), total);
    }

    public async Task<InsufficientStockOptionsDto> GetOptionsAsync(
        CancellationToken cancellationToken)
    {
        // Sequential reads: the scoped DbContext does not allow concurrent commands.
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

    private static string SelectClause => $"""
        SELECT i.sku AS "sku",
               i.department_code AS "department_code",
               COALESCE(dep.department_name, i.department_code) AS "department_name",
               i.class_code AS "class_code",
               COALESCE(cl.class_name, i.class_code) AS "class_name",
               i.category_code AS "category_code",
               COALESCE(cat.category_name, i.category_code) AS "category_name",
               i.brand_code AS "brand_code",
               i.model AS "model",
               i.supplier_code AS "supplier_code",
               COALESCE(sup.supplier_name, i.supplier_code) AS "supplier_name",
               i.color AS "color",
               i.size AS "size",
               i.material_code AS "material_code",
               COALESCE(mat.material_description, i.material_code) AS "material_description",
               i.diameter AS "diameter",
               i.sphere AS "sphere",
               i.cylinder AS "cylinder",
               i.base_curve AS "base_curve",
               i.qty_total_on_hand AS "qty_on_hand",
               {OnOrder} AS "qty_sale_order"
        """;

    private static string SortColumn(string? sortBy) => (sortBy ?? "sku").ToLowerInvariant() switch
    {
        "department" or "departmentname" => "COALESCE(dep.department_name, i.department_code)",
        "class" or "classname" => "COALESCE(cl.class_name, i.class_code)",
        "category" or "categoryname" => "COALESCE(cat.category_name, i.category_code)",
        "brand" or "brandcode" => "i.brand_code",
        "model" => "i.model",
        "supplier" or "suppliername" => "COALESCE(sup.supplier_name, i.supplier_code)",
        "color" => "i.color",
        "size" => "i.size",
        "material" or "materialdescription" => "COALESCE(mat.material_description, i.material_code)",
        "diameter" => "i.diameter",
        "sphere" or "sp" => "i.sphere",
        "cylinder" or "cy" => "i.cylinder",
        "basecurve" or "bc" => "i.base_curve",
        "qtyonhand" or "onhand" => "i.qty_total_on_hand",
        "qtysaleorder" or "onorder" => OnOrder,
        "insufficient" => $"(i.qty_total_on_hand - {OnOrder})",
        _ => "i.sku",
    };

    private static InsufficientStockRowDto Map(StockRow row) => new(
        row.Sku,
        row.DepartmentCode,
        row.DepartmentName,
        row.ClassCode,
        row.ClassName,
        row.CategoryCode,
        row.CategoryName,
        row.BrandCode,
        row.Model,
        row.SupplierCode,
        row.SupplierName,
        row.Color,
        row.Size,
        row.MaterialCode,
        row.MaterialDescription,
        row.Diameter,
        row.Sphere,
        row.Cylinder,
        row.BaseCurve,
        row.QtyOnHand,
        row.QtySaleOrder,
        row.QtyOnHand - row.QtySaleOrder);

    private sealed class StockRow
    {
        public string Sku { get; set; } = string.Empty;

        public string? DepartmentCode { get; set; }

        public string? DepartmentName { get; set; }

        public string? ClassCode { get; set; }

        public string? ClassName { get; set; }

        public string? CategoryCode { get; set; }

        public string? CategoryName { get; set; }

        public string? BrandCode { get; set; }

        public string? Model { get; set; }

        public string? SupplierCode { get; set; }

        public string? SupplierName { get; set; }

        public string? Color { get; set; }

        public string? Size { get; set; }

        public string? MaterialCode { get; set; }

        public string? MaterialDescription { get; set; }

        public double? Diameter { get; set; }

        public double? Sphere { get; set; }

        public double? Cylinder { get; set; }

        public double? BaseCurve { get; set; }

        public int QtyOnHand { get; set; }

        public int QtySaleOrder { get; set; }
    }
}
